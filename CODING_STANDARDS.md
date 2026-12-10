# Coding standards

Judgement rules for review. Mechanical rules are enforced by the build
(analyzers, `.editorconfig`) and are not repeated here.

## Tests

- Every new integration `check` can fail: name the regression that turns it
  red. A `grep -c` matches text that regression would produce, with the exact
  case; a "nothing changed" check runs after a change that could have
  changed something.
- Expected values come from the spec or a worked example, never recomputed
  the way the code computes them.
