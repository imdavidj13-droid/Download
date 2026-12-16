# Video detection reliability

The floating button no longer requires a network-backed video to be actively playing. A paused or ended clip remains eligible if its media source can still be associated. Playback events from another player do not dismiss the open menu. The menu is dismissed if its own player disappears, changes identity, becomes protected, or leaves the visible area.

For X, matching uses exact media identifiers from the player poster, current source, or an unambiguous thumbnail within the player. Background posters are considered. If the poster disappears during playback, a previously matched ID can be retained for the same media object and post, invalidated on emptied/encrypted events or conflicting evidence. Resource timing and bounded per-frame network caches retain more observed sources during scrolling. Audio-only candidates are excluded from the video menu. No guessed CDN URLs or unrelated timeline sources are offered.

Regression coverage checks direct and blob-backed Chromium playback, HLS request detection, pause/end-state visibility, unambiguous X IDs and audio candidate rejection. These are controlled fixtures; live X behavior remains subject to manual verification. For a missing button, enable Advanced video diagnostics in the extension and inspect the active tab; share the reason text without signed URLs or tokens.

The previous release v0.6.113 includes the independent browser confirmation window, audio-selection changes and automatically saved toggles. The follow-up reliability improvements require a new verified preview.
