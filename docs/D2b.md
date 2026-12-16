# D2b — Lumen branding and restart recovery

Lumen is the working product name, not a final trademark clearance. Repository, namespaces, data directory and preview executable remain Download to avoid breaking build paths and existing preferences.

Implemented:
- versioned local JSON download history, written atomically on lifecycle changes;
- stable transfer IDs and partial file locations;
- durable partial byte checkpoints tied to the original URL, effective URL, strong ETag and expected total length;
- restart restoration of history; interrupted active downloads return paused and can be resumed manually;
- safe restart from zero when a server does not provide a usable strong validator or rejects the previous representation;
- a per-user instance lock to avoid concurrent writers;
- smoke checks for history round-trip and resumed byte integrity following an interrupted response.

Recovery is conservative. If a destination already exists when restoring an unfinished record, it is marked failed rather than assumed complete or overwritten. Corrupt history is retained and new transfers are blocked until the storage problem is resolved. Full download URLs and checkpoint metadata are stored locally in clear text for recovery; they may include sensitive query strings. No cloud syncing or telemetry. A privacy setting for history retention and protection of stored URLs is still required. JSON is transitional; the SQLite migration and segmented parallel downloads remain pending. Preview close is not yet a graceful background/tray lifecycle. Second app launch currently exits rather than bringing the existing window forward. No manual Windows runtime test yet.
