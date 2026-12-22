Read PRODUCT.md first. It holds the goals, non-goals, current milestone and code style. Follow it strictly.

- Only work on the current milestone in PRODUCT.md.
- Keep code simple and readable, as described under "Code style". No showing off.
- Never commit secrets, tokens or real Home Assistant URLs. Tests use fakes, not a live Home Assistant.
- Build and test with `dotnet build` and `dotnet test` from the repo root.
