using Download.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    DispatcherQueueTimer? queueTimer;
    void InitializeQueueTimer()
    {
        queueTimer=DispatcherQueue.CreateTimer();queueTimer.Interval=TimeSpan.FromSeconds(2);
        queueTimer.Tick+=(_,_)=>
        {
            Pump();
            try
            {
                if(theme.SystemMode&&theme.Current.Base!=ThemeManager.SystemBase()&&root.XamlRoot!=null)
                {theme.FollowSystem();CloseProgressWindows();BuildShell();}
            }
            catch(IOException){}
        };queueTimer.Start();
    }
    async Task QueueSettings()
    {
        var panel=new StackPanel{Spacing=10};
        var current=selected;
        var candidates=items.Where(i=>i.State is TransferState.Queued or TransferState.Paused or TransferState.Failed or TransferState.Stopped).ToArray();
        if(candidates.Length==0){await Notice("Queues and scheduler","Add or pause a download to configure its priority and start time.");return;}
        var list=new ComboBox{Header="Download",ItemsSource=candidates,DisplayMemberPath="Name",HorizontalAlignment=HorizontalAlignment.Stretch};
        var priority=new ComboBox{Header="Priority",ItemsSource=Enum.GetNames<DownloadPriority>()};
        var names=new[]{"Default"}.Concat(DownloadRules.Queues(preferences.Current.QueueRules).Select(x=>x.Name)).ToArray();
        var queue=new ComboBox{Header="Queue",ItemsSource=names};
        var limit=new NumberBox{Header="KiB/s (−1 = default, 0 = unlimited)",Minimum=-1,Maximum=1000000};
        var enabled=new CheckBox{Content="Release to queue",IsChecked=false};
        var scheduled=new CheckBox{Content="Start no earlier than a specified time"};
        var date=new CalendarDatePicker{Header="Local date",MinDate=DateTimeOffset.Now.Date};
        var time=new TimePicker{Header="Local time",ClockIdentifier="24HourClock"};
        var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=B("error")};
        void Load()
        {
            if(list.SelectedItem is not DownloadItem item)return;
            queue.SelectedItem=names.Contains(item.QueueName)?item.QueueName:"Default";
            limit.Value=item.LimitKiB??-1;
            priority.SelectedIndex=(int)item.Priority;enabled.IsChecked=item.StartRequested;
            scheduled.IsChecked=item.NotBefore.HasValue;
            var local=item.NotBefore?.ToLocalTime()??DateTimeOffset.Now.AddMinutes(5);
            date.Date=local;time.Time=local.TimeOfDay;
        }
        list.SelectionChanged+=(_,_)=>Load();
        list.SelectedItem=candidates.FirstOrDefault(x=>x.Id==current?.Id)??candidates[0];
        panel.Children.Add(list);panel.Children.Add(queue);panel.Children.Add(limit);panel.Children.Add(priority);panel.Children.Add(enabled);panel.Children.Add(scheduled);
        panel.Children.Add(date);panel.Children.Add(time);
        panel.Children.Add(new TextBlock{Text="Schedules run while Lumen is open. Priority affects waiting downloads, not active transfers.",TextWrapping=TextWrapping.Wrap,Foreground=B("mutedText")});
        panel.Children.Add(error);
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title="Queue and scheduler",Content=new ScrollViewer{Content=panel,MaxHeight=480},PrimaryButtonText="Save",CloseButtonText="Cancel"};
        dialog.PrimaryButtonClick+=(_,e)=>
        {
            try
            {
                if(list.SelectedItem is not DownloadItem item||priority.SelectedIndex<0)throw new FormatException("Choose a download and priority.");
                var live=items.FirstOrDefault(x=>x.Id==item.Id);
                if(live is null||running.ContainsKey(item.Id)||live.State==TransferState.Completed)throw new InvalidOperationException("Download is no longer available for scheduling.");
                DateTimeOffset? start=null;
                if(scheduled.IsChecked==true)
                {
                    if(date.Date is null)throw new FormatException("Choose a date.");
                    var local=DateTime.SpecifyKind(date.Date.Value.Date+time.Time,DateTimeKind.Unspecified);
                    var zone=TimeZoneInfo.Local;
                    if(zone.IsInvalidTime(local)||zone.IsAmbiguousTime(local))throw new FormatException("Choose a time outside the daylight saving transition.");
                    start=new DateTimeOffset(local,zone.GetUtcOffset(local)).ToUniversalTime();
                    if(start<=DateTimeOffset.UtcNow)throw new FormatException("Choose a future time.");
                }
                var index=items.FindIndex(x=>x.Id==item.Id);
                if(!double.IsFinite(limit.Value)||limit.Value!=Math.Truncate(limit.Value))throw new FormatException("Choose a whole number.");
                var next=live with{QueueName=(string)queue.SelectedItem,LimitKiB=limit.Value<0?null:(int)limit.Value,State=TransferState.Queued,Priority=(DownloadPriority)priority.SelectedIndex,NotBefore=start,StartRequested=enabled.IsChecked==true,Error=null};
                items[index]=next;
                if(!SaveHistory()){items[index]=live;throw new IOException("Could not save queue settings.");}
                if(selected?.Id==item.Id)selected=next;
                Refresh();
            }
            catch(Exception ex){e.Cancel=true;error.Text=ex.Message;}
        };
        if(await dialog.ShowAsync()==ContentDialogResult.Primary)Pump();
    }
}
