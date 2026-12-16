# D0–D6 completion register

Continue from the existing implementation rather than restarting development. Checkpoints are closed only after appropriate automated and manual verification. Last verified baseline: build #133; real X feed download with audio and standalone browser dialog confirmed by user.

## Current completion work — D4
- Implemented: optional instant download of explicitly selected browser sources. Disabled by default; automatic interception still requires confirmation. The existing durable queue and media validation are used.
- Implemented: remember destination per category from the independent download information window; shared routing applies remembered folders before custom category rules and default routing. Settings > Categories lists and clears saved destinations.
- Added settings serialization, default, category override and invalid path tests. New CI and manual acceptance pending.
- Remaining: Download All with correctly associated sources and explicit confirmation, browser installation/update guidance, signed/store-distributed extensions, wider browser and live-site acceptance, direct-post regression retest.

## Remaining closure
- D0: assess separation of storage/media and view-model responsibilities without destabilizing working features.
- D1: comprehensive control-state styling, theme consistency, high contrast, keyboard and DPI/accessibility validation.
- D2: adaptive connection management, robust remote filenames, transfer benchmarks, large-history performance and checkpoint validation.
- D3: sleep/resume behavior, notification options and background lifecycle validation.
- D5: additional clear stream compatibility and output/audio verification.
- D6: verify upgrade shutdown in actual use, security review, supported Windows/browser matrix, optional update checks, signing and final release acceptance.

Code signing and public browser store publication depend on external accounts and credentials; do not claim them complete based on a local build.
