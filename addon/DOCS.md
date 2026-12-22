# Grubbling

Tell your home what you want in plain text. Grubbling turns it into rules, plans and actions in Home Assistant.

## Get started

1. Start the add-on and open **Grubbling** in the sidebar.
2. Under **Settings → AI**, add a provider (any OpenAI-compatible API, or Ollama) with a model, and press its test button.
3. For anything that depends on the electricity price, pick your price sensor under **Settings → Electricity price**.
4. On the **Instructions** tab, write what you want, such as *"Turn off the hallway light at 23:00 every day."* Read the
   draft, and press **Start preview** to see what it would do.
5. When you trust it, turn off **Dry run** in the add-on's Configuration tab, restart, and press **Go live** on the
   instruction.

## What you pay, power and solar

Under **Settings → Electricity price → What you pay**. Everything there is off until you fill it in.

- **VAT and fees** are added to the sensor's price. The plans, the chart and the AI then use what you really pay, so a price
  limit in an instruction, such as "over 6 kr/kWh", means the price with fees.
- **Extra weekday daytime fee** is for a grid fee that is higher in the day. It follows the clock and Monday to Friday, not
  holidays or months, so change it when your tariff's season does.
- **Power limit for goals** plans the goals' devices so they do not draw more than this together. If a deadline cannot be
  met under the limit, the deadline wins and the plan says so. Goals also keep clear of what the day plan switches on, such
  as a car charger that waits for cheap hours. It is not a fuse guard: rules, heating and the rest of the home are not
  counted, nor a charger that switches on by itself because its period is about to end.
- **Count my solar panels** lets goals and the day plan use your own sun. Choose a solar forecast in Home Assistant's Energy dashboard
  first. Goals choose first, and the day plan is told what is left when it is made. A goal's run in the sun is counted at
  what you would have been paid for the electricity, on its card and the Economy tab too. That rests on the forecast, not
  on what the panels made. The Economy tab still counts the energy of the day plan's devices at the grid's price.

The power limit and solar need each device's power in kW, under Settings → Devices.

## Options

- **Dry run** is on from the start: Grubbling plans and shows everything, and switches nothing.
- **AI limit per day:** the most the AI may cost in a day (UTC), in the currency of the prices you gave the models. A model
  without a price is not counted, so give each paid model its price under Settings → AI.
- **Notify about problems:** a notify service, such as `notify.mobile_app_pixel`, that hears about failed calls and
  warnings, such as a disk that is 90% full. At most one message every 15 minutes, and none in a dry run.
- **Direct API:** keep this off. It opens the API on port 8099, which has no login, to others than Home Assistant.
- **InfluxDB:** only when your home sends its history there too. A read-only user is enough.

Restart the add-on after a change.

## Good to know

- Rules are Home Assistant automations. They keep running while Grubbling is stopped, and stay if you uninstall it. Delete
  your instructions before you uninstall.
- Goals, adjustments and agents run inside the add-on, so they stop when it stops. A device keeps the setting it had.
- A device you mark as protected under **Settings → Devices** is never controlled by Grubbling.
- Your instructions, the names and states of the devices involved, and the prices are sent to the AI provider you choose.
  A local model through Ollama keeps them at home.
- AI keys are part of Home Assistant's backups, so use encrypted backups.

## When something does not work

- **"The AI is not set up":** add a provider and a model under Settings → AI.
- **Nothing happens on a device:** check whether dry run is on, whether the device is protected, and the timeline under
  History, which says why each step ran or was skipped.
- **The AI has reached its limit:** raise the limit per day, or wait until midnight UTC.
