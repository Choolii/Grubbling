# Grubbling

**Tell your home what you want in plain text. Grubbling turns it into rules, plans and actions in Home Assistant.**

> *"Lower the heat pump when electricity is expensive, unless it is under 20 °C inside."*
>
> *"Keep the water hot for showers at 06:30 and 18:00, as cheaply as possible."*

An AI model of your choice reads what you write and drafts it. Plain, tested code then checks it, schedules it and
runs it. Every action comes with a one-line reason. You read each instruction and choose when to let it control devices.

![The Home tab: what the agents are doing, two days of electricity prices, and when the heat pump, the car charger, the water heater and the dishwasher run](docs/images/home.png)

*A demo home with made-up prices. The car, the water heater and the dishwasher run in the cheap hours of the night,
and the heat pump warms the house before the expensive hours and is lowered during them.*

## Status: alpha, looking for testers

Grubbling runs every day in one home, with real devices. That is milestone M7 in [PRODUCT.md](PRODUCT.md). There is no
release yet, and it has not been tried in many homes.

**About the version number:** the add-on's version (such as 0.52.0) goes up with every build, so Home Assistant
notices an update. It is not a release. Releases will be tagged and listed in [CHANGELOG.md](CHANGELOG.md).

**Still to come:** an install that is just a repository URL in Home Assistant (no building). Until then you build
the add-on yourself, as the quick start shows.

## The words it uses

- **Instruction:** what you write, in your own words. It becomes a rule, a goal, an adjustment or an AI decision.
- **Rule:** "when X, do Y". It runs as a Home Assistant automation, with no AI at run time.
- **Goal:** "have X done by a time, as cheaply as possible", such as a hot water heater by 06:30.
- **Adjustment:** "change a device when electricity is expensive, within limits", such as a heat pump.
- **Day plan:** the AI's plan for today's adjustments, made from the prices. Code checks it and runs it.
- **AI decision:** "each time new prices come, let the AI judge whether this should be on". The AI is asked every time,
  and may only turn one device on or off, with the services you approved.
- **Agent:** a small AI helper with a mission and the tools you give it.

[docs/EXAMPLES.md](docs/EXAMPLES.md) shows real instructions and what they became. This is one on its page:

![The page of an instruction that lowers the heat pump: its limits, its guard and its plan for today and tomorrow](docs/images/instruction.png)

What works today:

- **Instructions** in plain text become rules ("when X, do Y"), goals ("hot by 06:30, cheaply") or price adjustments
  ("lower it when it is expensive"). The AI asks when something is missing.
- **What you really pay:** VAT, fees and a daytime grid fee on top of the price sensor. Goals can also keep under a power
  limit together, and run on your own solar power.
- **A day plan** for price adjustments. The AI looks at today's and tomorrow's prices and plans when and how much to
  lower, inside the limits you set. Code guards the hard limits, and the plan is made again when something it watches
  changes.
- **A daily review** of what happened, and short lessons per adjustment that the next plan reads.
- **Preview:** start a rule or goal in preview from its instruction page. It shows the actions it would call, or the
  condition that stopped it, and calls no device. **Go live** switches it on once add-on dry run is off.
- **Agents:** small AI helpers with a mission, a schedule or an event, and the tools you pick. They can read, write a
  note, notify you, suggest, and ask you questions. Acting on a device needs your approval, or a right you give per
  device. You chat with each one on the Messages tab, and Grubbling itself is first there: ask it what happened, or why.
  It reads everything and changes nothing.
- **Handbooks** (Settings): what to keep in mind about devices and sensors that work as one, such as a heat pump and the
  thermometers that are its real thermostat. The day plan, new instructions and the agents read them.
- **Needs attention** on the Home tab: the questions that wait for your answer, and the calls and expected outcomes that
  failed in the last day.
- **Quotas:** a switch that needs an amount in each period, such as an EV charger that needs 40 kWh a week. The day plan
  picks the cheapest hours, and code counts what is done.
- **Economy and Storage tabs:** what the AI costs and what the goals saved, and what fills the disk, with an agent that
  asks before it disables an entity or clears its history.
- **A timeline** of every action, skip and error, with its reason.

What is less tested:

- Homes other than the author's: other price sensors, other heat pumps, other languages.
- Local models through Ollama. Most use so far has been with OpenAI-compatible APIs.

**Who it is for:** Home Assistant users who are comfortable with add-ons, have an electricity price sensor and devices
worth shifting (a heat pump, a water heater, a dishwasher), and want to read and correct what an AI proposes.

**Not for you yet** if you want a one-click install, or if a wrong action in your home would be a real problem. Keep
dry run on until you trust what you see.

## Requirements

To run it:

- **Home Assistant 2026.11.0 or newer,** with add-ons (Home Assistant OS or Supervised). Older versions are not
  supported: your rules run as Home Assistant automations, and Grubbling sees their runs through a field the automation
  events carry only since 2026.11.
- **An AI model:** any OpenAI-compatible API, or a local model through Ollama. Your own key, your own cost. A normal
  day is a handful of calls.
- **For price plans:** an electricity price sensor with today's and tomorrow's prices, such as Nord Pool. Grubbling
  learns how to read it once and shows you a preview.
- **History on** (the recorder), so goals can see how long a device has already run.

To build it, which is needed until there is a release:

- **The .NET 10 SDK and PowerShell 7** on your computer, Windows, macOS or Linux. Home Assistant machines are often too
  small to build .NET, so the add-on is built on your computer and copied over.

## Quick start

1. **Build the add-on.** From the repo root, run `pwsh scripts/prepare-addon.ps1`.
2. **Copy it to Home Assistant.** Copy the `addon/` folder to Home Assistant's `/addons` folder as
   `/addons/grubbling`.
   - On Windows, with the Samba add-on: `pwsh scripts/deploy-addon.ps1 -Share \\<your-ha>\addons` builds and copies.
   - On macOS or Linux, with the SSH add-on: `rsync -a --delete addon/ root@<your-ha>:/addons/grubbling/`.
3. **Install it.** In Home Assistant, open Settings → Add-ons → Add-on store, the menu, and Check for updates.
   Grubbling shows under local add-ons. Install it and start it. A Grubbling panel appears in the sidebar.
4. **Add an AI provider.** In the panel, open Settings → AI. Add the provider's address, model and key, and test it.
5. **Leave dry run on.** The add-on option `dry_run` is on by default. Grubbling then plans everything and shows what
   it *would* do, but calls no device. Turn it off in the add-on's Configuration tab when you trust what you see.
6. **Write your first instruction.** On the Instructions tab, write something like *"Turn off the hallway light at
   23:00 every day."* Read the draft and the checks, and press **Start preview**. The instruction page shows what it
   would do and which condition stopped it, if any. Goals can be previewed the same way. When you trust the preview,
   turn off add-on dry run and press **Go live** on the instruction.

For price plans, pick your sensor under Settings → Electricity price first. For a device that works with other devices,
such as a heat pump with its own thermometers, write a handbook under Settings → Handbooks. Settings → Get to know the home lets the
AI look through your devices once and ask about what it cannot work out.

More detail is in [addon/README.md](addon/README.md).

## Safety

Read this before you turn dry run off.

- **What dry run off changes:** Grubbling calls Home Assistant services on the devices your instructions name. Before
  each call it checks that the device exists, is not protected, and has not just been changed by hand. A change you
  make by hand always wins: Grubbling backs off.
- **Protected devices** (Settings → Devices) are never controlled by Grubbling.
- **Agents** never act on a device on their own unless you allowed it, both for the agent and for the device.
  Otherwise they ask, and you approve or reject on the Home tab.
- **For rules, goals and adjustments, the AI never calls a device.** It drafts and plans; code checks every step and runs it.
- **AI decisions and agents are the exception:** there the AI asks for the call while it runs. Code only lets through the
  devices and services you approved, never a protected device, and at most 3 calls a run and 10 a day. Unless you allowed
  agents to act on that device (Settings → Devices), you are asked first.
- **A limit on what the AI may cost:** set `ai_daily_limit` in the add-on's Configuration. When a day (UTC) has cost that
  much, no more AI calls are made until the next. Only models you gave a price are counted. Rules and goals keep running.
- **Hear about problems:** set `problem_notify_service`, such as `notify.mobile_app_pixel`, and failed calls and warnings
  are sent there, at most one message every 15 minutes. Without it they wait on the Home tab.
- **Your AI keys** are stored in the add-on's `/data/providers.json`. Home Assistant includes that file in backups,
  so use encrypted backups.
- **Direct API access:** only Home Assistant's own login reaches the API, unless you turn on `direct_api` and open port
  8099 for testing. That API has **no login of its own**. Leave the option off and the
  port empty in the add-on's Network settings and use the panel, which goes through Home Assistant's login.
- **MCP:** the add-on can open port 8098 for an MCP client, such as an assistant. It is off until you enable it, and a
  client has its own name and token. A client only reads until you tick "May change" for it under Settings → MCP. A client
  that may change can write and delete instructions, and its changes show on the timeline under its name. It can never
  approve an agent's device action. Open the port only for a client you trust. [docs/MCP.md](docs/MCP.md) shows how.
- **What leaves your home:** your instructions, the names and states of the devices involved, prices and the day's
  events are sent to the AI provider you choose. Use a local model through Ollama if that matters to you. Two more, only
  if you turn them on: the price forecast asks spotnord.com and sends your price area, and learning a price sensor may
  read the integration's page on home-assistant.io.

## Removing Grubbling

Your rules are Home Assistant automations, so they keep running while Grubbling is stopped or updating. That also means
they stay when you uninstall the add-on.

- **To remove one instruction:** delete it on the Instructions tab. Grubbling deletes its automation too.
- **To remove Grubbling completely:** delete your instructions first, then uninstall the add-on. If you uninstalled it
  first, look under Settings → Automations for names beginning with "Grubbling: " or "Grubbling preview: ". Their ids start
  with `grubbling_`. Delete them there.
- **Goals, adjustments and agents** run inside the add-on, so they stop when it stops. A device keeps the setting it had
  at that moment.
- **The add-on's data** (`/data`, with your instructions and AI keys) is removed with the add-on, but stays in older
  Home Assistant backups.

## Help and contributing

- Found a bug or have an idea? [Open an issue](../../issues/new/choose). The templates ask for what helps most.
- Want to change code? See [CONTRIBUTING.md](CONTRIBUTING.md).
- Found a security problem? Please report it privately, as [SECURITY.md](SECURITY.md) describes.

## Development

```bash
dotnet build
dotnet test
node --test "tests/page/*.test.mjs"
```

The code style and the current milestone are in [PRODUCT.md](PRODUCT.md). Please read it first.

## License

Copyright (C) 2026 Choolii. Grubbling is open source under the GNU Affero General Public License, version 3 only
(AGPL-3.0-only), see [LICENSE](LICENSE). In short: use it, change it and share it. If you give others a changed version, or
let them use it over a network, you must offer them its source code under the same license.

The headline font, Bricolage Grotesque, has its own license, the
[SIL Open Font License](src/Grubbling/wwwroot/fonts/OFL.txt).
