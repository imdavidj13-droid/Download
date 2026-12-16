using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Download.Core;

namespace Download.Engine;

// Only completed, flushed segments are reusable. The server must confirm the same
// strong validator, effective URI, size and exact range on every response.
internal sealed class SegmentedTransfer(Uri source, string partialPath, string destination)
{
    static async Task<string> Hash(string path,CancellationToken token)
    {
        await using var stream=File.OpenRead(path);
        return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream,token));
    }
    const long MinimumSegment = 1024 * 1024;
    const long MinimumFile = 8 * MinimumSegment;
    readonly string directory = partialPath + ".segments";
    string ManifestPath => Path.Combine(directory, "manifest.json");
    sealed record Manifest(string Source, string Effective, string Tag, long Total, int Count);
    sealed class RangeRejectedException : Exception { }
    readonly record struct Part(int Index, long Start, long End)
    {
        public long Length => End - Start + 1;
    }
    static CancellationTokenSource Deadline(CancellationToken token, int seconds)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        return cts;
    }
    static bool Identity(HttpResponseMessage r) => r.Content.Headers.ContentEncoding.All(x => x.Equals("identity", StringComparison.OrdinalIgnoreCase));
    static bool Strong(EntityTagHeaderValue? tag) => tag is { IsWeak: false } && tag.Tag != "*";
    string SegmentPath(Part part) => Path.Combine(directory, $"{part.Index:D2}.segment");
    static Part[] Partition(long length, int count)
    {
        var result = new Part[count];
        long start = 0;
        for (int i = 0; i < count; i++)
        {
            long size = length / count + (i < length % count ? 1 : 0);
            result[i] = new(i, start, start + size - 1);
            start += size;
        }
        return result;
    }
    async Task<Manifest?> ProbeAsync(HttpClient client, DownloadSettings settings, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, source);
        request.Headers.Range = new RangeHeaderValue(0, 0);
        request.Headers.AcceptEncoding.ParseAdd("identity");
        using var slot=await TransferLimits.Acquire(source,settings,token).ConfigureAwait(false);
        using var deadline = Deadline(token, settings.IdleTimeoutSeconds);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        var range = response.Content.Headers.ContentRange;
        var tag = response.Headers.ETag;
        var effective = response.RequestMessage?.RequestUri;
        if (response.StatusCode != HttpStatusCode.PartialContent || !Identity(response) ||
            range?.Unit != "bytes" || range.From != 0 || range.To != 0 || range.Length is not long total ||
            total < MinimumFile || !Strong(tag) || effective is null ||
            response.Content.Headers.ContentLength is long declared && declared != 1) return null;
        await using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        var probe = new byte[2];
        if (await body.ReadAsync(probe.AsMemory(0, 1), deadline.Token).ConfigureAwait(false) != 1 ||
            await body.ReadAsync(probe.AsMemory(1, 1), deadline.Token).ConfigureAwait(false) != 0) return null;
        // Large files keep a backlog so idle connections can pick up more work.
        var count = (int)Math.Min(32,Math.Min(total/MinimumSegment,
            Math.Max(settings.ConnectionsPerFile,total/(4*MinimumSegment))));
        return new(source.AbsoluteUri, effective.AbsoluteUri, tag!.ToString(), total, count);
    }
    public async Task<bool> TryRunAsync(HttpClient client, DownloadSettings settings, Action<TransferProgress> report, CancellationToken token)
    {
        Manifest? manifest;
        try { manifest = await ProbeAsync(client, settings, token).ConfigureAwait(false); }
        catch (HttpRequestException) { return false; }
        catch (IOException) { return false; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
        if (manifest is null || manifest.Count < 2) return false;
        if (Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Unexpected segment directory reparse point.");
        Manifest? old = null;
        try { if (File.Exists(ManifestPath)) old = JsonSerializer.Deserialize<Manifest>(LocalSecrets.Open(File.ReadAllText(ManifestPath))); }
        catch (Exception ex) when(ex is JsonException or FormatException or System.Security.Cryptography.CryptographicException) { }
        if(old is {Count:>=2 and <=32} && (manifest with{Count=old.Count})==old)manifest=old;
        if (!settings.ResumePartial || manifest != old) Discard();
        Directory.CreateDirectory(directory);
        using (var output = new FileStream(ManifestPath + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            output.Write(System.Text.Encoding.UTF8.GetBytes(LocalSecrets.Seal(JsonSerializer.Serialize(manifest))));
            output.Flush(true);
        }
        File.Move(ManifestPath + ".tmp", ManifestPath, true);
        var parts = Partition(manifest.Total, manifest.Count);
        var counts = new long[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            var path = SegmentPath(parts[i]);
            if (File.Exists(path) && new FileInfo(path).Length == parts[i].Length &&
                File.Exists(path+".hash") && new FileInfo(path+".hash").Length==64 &&
                File.ReadAllText(path+".hash")==await Hash(path,token)) counts[i] = parts[i].Length;
            else File.Delete(path);
        }
        long initial = counts.Sum();
        var watch = Stopwatch.StartNew();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        int rejected = 0;
        object progressGate = new();
        double lastReport = -1;
        void Report(bool force = false)
        {
            lock (progressGate)
            {
                double elapsed = watch.Elapsed.TotalSeconds;
                if (!force && elapsed - lastReport < .25) return;
                lastReport = elapsed;
                long received = 0;
                for (int i = 0; i < counts.Length; i++) received += Interlocked.Read(ref counts[i]);
                report(new(received, manifest.Total, Math.Max(0, received - initial) / Math.Max(.001, elapsed)));
            }
        }
        Report(true);
        int active=0,limit=Math.Min(settings.ConnectionsPerFile,Math.Min(4,parts.Length)),streak=0;
        var capacity=new object();
        async Task Reserve()
        {
            while(true)
            {
                linked.Token.ThrowIfCancellationRequested();
                lock(capacity)
                {
                    if(active<limit){active++;return;}
                }
                await Task.Delay(50,linked.Token).ConfigureAwait(false);
            }
        }
        async Task Work(Part part)
        {
            if (counts[part.Index] == part.Length) return;
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    Interlocked.Exchange(ref counts[part.Index], 0);
                    try
                    {
                        await Reserve().ConfigureAwait(false);
                        try
                        {
                            await DownloadPart(client, manifest, part, settings, linked.Token, n =>
                        {
                            Interlocked.Exchange(ref counts[part.Index], n);
                            Report();
                            }).ConfigureAwait(false);
                            lock(capacity)
                            {
                                if(++streak>=limit){limit=Math.Min(settings.ConnectionsPerFile,limit+1);streak=0;}
                            }
                        }
                        finally{lock(capacity)active--;}
                        return;
                    }
                    catch (RangeRejectedException) { throw; }
                    catch (Exception e) when (!linked.IsCancellationRequested && attempt < settings.RetryCount &&
                        (e is HttpRequestException || e is IOException || e is OperationCanceledException))
                    {
                        lock(capacity){limit=Math.Max(1,limit/2);streak=0;}
                        await Task.Delay(TimeSpan.FromSeconds(Math.Min(10, attempt + 1)), linked.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (RangeRejectedException) { Interlocked.Exchange(ref rejected, 1); linked.Cancel(); throw; }
            catch { linked.Cancel(); throw; }
        }
        try
        {
            await Parallel.ForEachAsync(parts,new ParallelOptions{MaxDegreeOfParallelism=settings.ConnectionsPerFile,CancellationToken=token},
                async (part,_)=>await Work(part)).ConfigureAwait(false);
        }
        catch when (Volatile.Read(ref rejected) != 0 && !token.IsCancellationRequested)
        {
            Discard();
            return false;
        }
        token.ThrowIfCancellationRequested();
        // Assemble on the same volume as the destination, then rename atomically.
        string assembled = Path.Combine(directory, "assembled.tmp");
        await using (var output = new FileStream(assembled, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
        {
            foreach (var part in parts)
            {
                await using var input = new FileStream(SegmentPath(part), FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
                if (input.Length != part.Length) throw new IOException("Segment length changed during assembly.");
                await input.CopyToAsync(output, token).ConfigureAwait(false);
            }
            if (output.Length != manifest.Total) throw new IOException("Assembled length does not match the server.");
            output.Flush(true);
        }
        token.ThrowIfCancellationRequested();
        File.Move(assembled, destination, false);
        try { Discard(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        report(new(manifest.Total, manifest.Total, 0));
        return true;
    }
    async Task DownloadPart(HttpClient client, Manifest manifest, Part part, DownloadSettings settings, CancellationToken token, Action<long> progress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, source);
        request.Headers.Range = new RangeHeaderValue(part.Start, part.End);
        request.Headers.IfRange = new RangeConditionHeaderValue(EntityTagHeaderValue.Parse(manifest.Tag));
        request.Headers.AcceptEncoding.ParseAdd("identity");
        using var slot=await TransferLimits.Acquire(source,settings,token).ConfigureAwait(false);
        using var deadline = Deadline(token, settings.IdleTimeoutSeconds);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) throw new RangeRejectedException();
        response.EnsureSuccessStatusCode();
        var range = response.Content.Headers.ContentRange;
        if (response.StatusCode != HttpStatusCode.PartialContent || !Identity(response) ||
            range?.Unit != "bytes" || range.From != part.Start || range.To != part.End || range.Length != manifest.Total ||
            !Strong(response.Headers.ETag) || response.Headers.ETag!.ToString() != manifest.Tag ||
            response.RequestMessage?.RequestUri?.AbsoluteUri != manifest.Effective ||
            response.Content.Headers.ContentLength is long declared && declared != part.Length) throw new RangeRejectedException();
        var path = SegmentPath(part);
        var temp = path + ".tmp";
        await using var input = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
        {
            var buffer = new byte[128 * 1024];
            long received = 0;
            while (true)
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(settings.IdleTimeoutSeconds));
                int count = await input.ReadAsync(buffer, deadline.Token).ConfigureAwait(false);
                deadline.CancelAfter(Timeout.InfiniteTimeSpan);
                if (count == 0) break;
                await TransferLimits.Pace(count,settings,token).ConfigureAwait(false);
                received += count;
                if (received > part.Length) throw new RangeRejectedException();
                await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                progress(received);
            }
            if (received != part.Length) throw new IOException("Incomplete segment.");
            output.Flush(true);
        }
        token.ThrowIfCancellationRequested();
        File.Delete(path+".hash");
        File.Move(temp, path, true);
        File.WriteAllText(path+".hash",await Hash(path,token).ConfigureAwait(false));
    }
    public void Discard()
    {
        if (!Directory.Exists(directory)) return;
        // Never traverse a reparse point or delete arbitrary files recursively.
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Unexpected segment directory reparse point.");
        for (int i = 0; i < 32; i++)
        {
            var path = Path.Combine(directory, $"{i:D2}.segment");
            File.Delete(path);
            File.Delete(path + ".tmp");
            File.Delete(path + ".hash");
        }
        File.Delete(ManifestPath);
        File.Delete(ManifestPath + ".tmp");
        File.Delete(Path.Combine(directory, "assembled.tmp"));
        Directory.Delete(directory, false);
    }
}
