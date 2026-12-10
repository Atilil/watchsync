# Coding standards

Judgement rules for review. Mechanical rules are enforced by the build
(analyzers, `.editorconfig`) and are not repeated here.

## Tests

- Every new test or integration `check` can fail: name the regression that
  turns it red; a test pinning existing behaviour names the change it guards.
  A `grep -c` matches text that regression would produce, with the exact
  case; a "nothing changed" check asserts a value that regression would
  change.
- Expected values come from the spec or a worked example, never recomputed
  the way the code computes them.
- An integration scenario builds state through the API a real client uses
  (`/Sessions/Playing` then `/Sessions/Playing/Stopped`, `/UserPlayedItems`),
  so Jellyfin can actually produce that state. `POST /UserItems/{id}/UserData`
  is for scenarios about an external tool writing user data, and the
  scenario's comment says so.
