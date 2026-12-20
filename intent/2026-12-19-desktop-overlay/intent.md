# Intent: Point at anything on the screen (a desktop overlay for Mac and Windows)
Status: accepted.
Author: the owner (idea). Written 2026-12-19.
Accepted by the owner on 2026-12-19, in his own words: "make Telic run as a system-wide overlay on both the Mac and the PC, so I can point at anything on screen (any app, not just review pages) and comment or ask about it. My note should reach the right Claude session and get an answer back. Plan and build the Mac version, and hand the PC version to the PC orchestration session with the same design so both work alike. Keep it local."

## Problem
Telic can point at a part of a review page, an app page, a TV screen or a Blender scene. It cannot point at a part of any other app. The owner sees a thing in an app, and has to leave it to say what he wants.

## Proposed outcome
A small menu bar app on the Mac. A key (default Alt+C, Option+C on a Mac) turns on point mode over every display. A click picks one part of any app. A drag picks a group. The person writes a note. After the usual wait, the note goes to the Claude session for that app. The answer comes back as a card next to the part. A question from Claude shows as buttons or a field. The same design runs on Windows, with the Windows tools for the same jobs.

## User stories
Not needed: one surface, built to the existing surface contract.

## Constraints
- Local only. No network call, no listener, no telemetry, no new dependency beyond Swift, Python and the Apple frameworks.
- The kit is public. No personal name, client name or full personal path.
- The app asks for no permission by itself. It shows one card that names the exact System Settings pane. The person grants.
- The app is not installed, has no login item, and changes no setting by itself.
- Same wait, same states, same colors as the other surfaces (blue for the person, orange for the agent, a shape and a word on each state).
- Touches the root intent.md line "the worker does the change": no change to it.

## Out of scope
- The Windows app. This change writes the shared design (`protocol/desktop.md`) for the PC session. It builds no Windows code.
- Any new wake path. The app uses the server's own wake.
- Changing the owner's permission settings. The owner grants Accessibility, and optionally Screen Recording.
- A signed or notarised app, and a login item.

## How we will know it worked
- `swift test` in `templates/desktop/mac` passes, and a broken flip formula fails it.
- `python3 mcp/selftest.py` and `python3 protocol/conformance.py protocol/examples/desktop` pass.
- The built app, run with a made-up part, shows point mode and the comment box (screenshot).
- A real click through the app wrote a valid notes file in a scratch folder.

## Open questions
None.

## Change log
- 2026-12-19: written, accepted by the owner in his own words (above).
