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

Home Assistant reads `addon/config.yaml` from `main` and downloads the image named by its `version`. So a new version
reaches `main` only when you release it.

1. Raise `version` in `addon/config.yaml`, add a section to [CHANGELOG.md](CHANGELOG.md), and get it into `main`.
2. Push a tag that names the release: `git tag v0.54.1` and `git push origin v0.54.1`. The workflow tests, builds
   the images `ghcr.io/choolii/grubbling-amd64` and `-aarch64`, and makes the GitHub release. The tag must be
   "v" and the version from step 1, or the workflow stops. Every version before 1.0 becomes a pre-release.

Once, with the first release:

- When the workflow has run, make both images public under the account's Packages on GitHub, so Home Assistant can pull
  them without a login.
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
