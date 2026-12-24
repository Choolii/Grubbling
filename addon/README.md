# Grubbling add-on

Home Assistant add-on files. The add-on runs the Grubbling web app behind Home Assistant ingress on port 8099. For what
Grubbling is, the requirements and a quick start, see the [main README](../README.md).

The Grubbling panel in the Home Assistant sidebar has eight tabs:

- **Home:** today's prices, the day plan, what is planned and what ran, and what needs your attention.
- **Agents:** what each agent does and when, and where you add and change them.
- **Messages:** chat with Grubbling and with each agent.
- **Instructions:** write what you want, preview it, and activate, pause or delete it.
- **History:** the timeline and the daily reviews.
- **Economy:** what the AI costs and what the goals saved.
- **Storage:** what fills the disk and the recorder, and what to disable or clear.
- **Settings:** electricity price, devices, handbooks, getting to know the home, AI providers, MCP access, and about
  and safety.

## Files

- `config.yaml`: add-on metadata, watchdog (`/health`) and options: `log_level` and `dry_run`, which is on by
  default and makes Grubbling only show what it would do. `direct_api`, `ai_daily_limit` and `problem_notify_service` are
  described under Safety in the main README, and in `translations/en.yaml`, which names the options in Home Assistant. MCP is enabled and its token is created in Settings → MCP. The
  optional `influx_*` options let the storage tool read InfluxDB: `influx_url` (such as
  `http://a0d7b954-influxdb:8086`), `influx_database` (default `homeassistant`), and `influx_username` with
  `influx_password` for InfluxDB 1.x, or `influx_token` for 2.x. A read-only user is enough.
- `Dockerfile`: copies the app built by `scripts/prepare-addon.ps1`. Home Assistant builds it with this folder as the
  context.

## Install or update

Add `https://github.com/choolii/grubbling` as a repository in the add-on store, as the quick start in the
[main README](../README.md) shows. Updates then show up in Home Assistant by themselves.

## Build it yourself

For trying your own changes. You need the .NET 10 SDK and PowerShell 7 on your computer, Windows, macOS or Linux. Home
Assistant machines are often too small to build .NET, so the add-on is built on your computer and copied over. Home
Assistant treats this local copy as another add-on than the one from the repository, with its own data.

1. Build the app into this folder: `pwsh scripts/prepare-addon.ps1`, run from the repo root.
2. Copy the whole `addon/` folder to Home Assistant's `/addons` folder as `/addons/grubbling`, for example with the
   Samba or SSH add-on. `scripts/deploy-addon.ps1 -Share <path to the addons share>` does steps 1 and 2.
   If you copy by hand, remove the `image:` line from the copied `config.yaml`, or Home Assistant downloads the release
   instead of building your code.
3. In Home Assistant, open Settings → Add-ons → Add-on store, the menu, and Check for updates. Grubbling shows under
   local add-ons.
4. Install and start it, or press Update after raising `version` in `config.yaml`. Open the Grubbling panel, or check
   `/health` and `/health/ready` through ingress.

The app built in step 1 is gitignored. Run the script again after any change under `src/`.

## Connection and data

The app talks to Home Assistant through the Supervisor (`http://supervisor/core`) with the `SUPERVISOR_TOKEN` that
Home Assistant gives the add-on. No token needs to be configured.

AI providers are set up in the panel under Settings → AI, not in the add-on options. Each provider has its own address,
model and key, and one of them is the default. Keys are stored in the add-on's `/data/providers.json`, which Home
Assistant includes in backups, so use an encrypted backup.

Everything else Grubbling keeps (instructions, plans, reviews, the log) is JSON in `/data` too.

## Optional MCP endpoint

The Streamable HTTP endpoint is disabled by default and uses its own bearer token per client on port 8098. The port is
unpublished by default. A client only reads until you tick "May change" for it in Settings → MCP. To set it up, with Hermes as the example, see
[Connect an MCP client](../docs/MCP.md).

## Price plans and goals

- **A price sensor** with today's and tomorrow's prices, such as Nord Pool. Pick it under Settings → Electricity price.
  The AI learns once how to read it and shows a preview. Tomorrow's prices usually come out in the early afternoon.
- **History on** (the recorder), so the planner can see how long a device already ran in the current window.

## Troubleshooting

- **Grubbling does not show under local add-ons:** check that the folder is `/addons/grubbling` and holds
  `config.yaml`, then press Check for updates again.
- **The add-on will not install on an older Home Assistant:** it needs 2026.11.0 or newer.
- **The add-on starts but the panel is empty:** open the add-on's Log tab. Most often `addon/app` was not built, so run
  `scripts/prepare-addon.ps1` and copy again.
- **"The AI is not set up":** add a provider under Settings → AI and press its test button.
- **Nothing happens on a device:** check whether dry run is on (the add-on's Configuration tab), whether the device is
  protected (Settings → Devices), and the timeline, which says why each step ran or was skipped.
- **Port 8099 answers 403:** only Home Assistant's ingress may call it. To test the API from your own network, turn on the
  `direct_api` option and open the port. It has no login of its own, so turn both off afterwards.
