# Contributing

Thanks for wanting to help. Grubbling is in alpha, so the most useful help right now is **testing it in your home and
opening an issue** when something is wrong or unclear. The issue templates ask for what helps most.

## Before you write code

- **Read [PRODUCT.md](PRODUCT.md).** It holds the principles, the current milestone and the code style.
- **Open an issue first** for anything bigger than a small fix, so we can agree on it before you spend time.
- **Only work that moves the current milestone forward** is merged. Ideas for later are welcome as issues.

## The code style, in short

- Small files and small functions, with plain names.
- Air between steps. Return early instead of nesting.
- Comments say why, not what.
- No interface without two real implementations, and no code "for later".
- If it takes more than a minute to understand after a month away, simplify it.

## Build and test

You need the .NET 10 SDK. Node 22 or newer is only used to check the page scripts.

```bash
dotnet build
dotnet test
```

The page's scripts have a few tests of their own: `node --test "tests/page/*.test.mjs"`.

Every pull request is built and tested automatically. Please add tests for what you change. The tests use fakes for
Home Assistant and the AI, never a live home.

One check is off by default, because it asks a real AI model and costs a little: whether plain instructions are drafted as
the right kind. Run it after a change to the drafting prompt. The home in it is a fake one. Set `GRUBBLING_CHECK_URL` (such
as `http://localhost:11434/v1`), `GRUBBLING_CHECK_MODEL` and, if the server needs one, `GRUBBLING_CHECK_KEY`. Then run
`dotnet test --filter DraftingCheck`.

To try the add-on in your own Home Assistant, see [addon/README.md](addon/README.md).

## Releasing

For the maintainer. A release is a version tag; `.github/workflows/release.yml` does the rest.

1. Raise `version` in `addon/config.yaml`, and add a section to [CHANGELOG.md](CHANGELOG.md).
2. Push a tag that names the release: `git tag v0.1.0-alpha` and `git push origin v0.1.0-alpha`. The workflow tests, builds
   the images `ghcr.io/choolii/grubbling-amd64` and `-aarch64`, and makes the GitHub release. The images get the add-on's
   version from step 1, not the tag. A tag with a dash becomes a pre-release.

Once, before the first release:

- Make both images public under the account's Packages on GitHub, so Home Assistant can pull them without a login.
- Turn on the `image:` line in `addon/config.yaml`. From then on Home Assistant pulls the
  image instead of building. `scripts/deploy-addon.ps1` drops that line from local copies, so a local test still builds
  from your own code. With rsync, remove the line from the copied `config.yaml` yourself.
- Turn on private vulnerability reporting under the repository's Settings → Security, which
  [SECURITY.md](SECURITY.md) points to.

## Never commit

- keys, tokens or passwords;
- your Home Assistant address or IP;
- anything from your `/data` folder.

## License

Grubbling is licensed under the [AGPL, version 3](LICENSE), and so is your contribution.

Before your first contribution is merged, you will also be asked to sign a short agreement. You keep the copyright to your
work, and Choolii may also use it under other terms, such as in a paid service.
