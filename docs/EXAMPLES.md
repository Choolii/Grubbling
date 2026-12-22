# Examples

Instructions as people write them, and what Grubbling makes of them. The heat pump is from the home Grubbling runs in
today; the others show the same kinds with simpler devices. The device names are examples: Grubbling uses the devices
your home has, and asks when it cannot tell which one you mean.

What it "became" is shown the way the instruction's page shows it. Before anything runs, you read this and press
Activate.

## A rule: "when X, do Y"

> *Turn off the hallway light at 23:00 every day.*

Became a **rule**, which runs as a Home Assistant automation:

- At 23:00 every day
- Then turn off Hallway light

> *If the bathroom fan has run for an hour during the day, turn it off.*

Became a **rule**:

- When Bathroom fan turns on for 60 minutes
- Only if the time is between 08:00 and 22:00
- Then turn off Bathroom fan

## A goal: "done by a time, as cheaply as possible"

> *Keep the water hot for showers at 06:30 and 18:00, as cheaply as possible.*

Became a **goal**. Grubbling asked how long the heater needs, and the answer was 2 hours:

- Device: Water heater
- Run 2 h before 06:30, 18:00
- Every day

The planner picks the cheapest hours before each time, and plans again when new prices come.

## An adjustment: "change it when it is expensive"

> *I have an air heat pump that runs all day. I'd like to lower it when electricity is at its most expensive, unless
> it is under 20 degrees inside.*

Became an **adjustment**. The limits came from the pump and from what it was set to, so there was nothing to ask:

- Device: Heat pump
- Between 17 and 23 °C, back to the setting it had
- Not while Bedroom or Living room is below 20 °C
- Save when electricity is at its most expensive

Each day the AI plans when and how much to lower. On one day that was: *"Most expensive stretch 15–21, peak 1.74
kr/kWh. Lower to 19 °C."* On another, flat day, the plan was empty. Code checks every step against the limits and the
guard, and stops a lowering at once if a room gets too cold.

After each daily review, the adjustment's page shows what the AI learned about the house, which the next plan reads.

## An adjustment that runs in turns: "keep it warm, but only so long at a time"

> *The AC in the sauna cabin may never heat more than 45 minutes in a row, unless it is in the cheapest hours of the
> day. Then it may run 120 minutes.* Asked what the heat is for: *warm enough to keep damp out, 16 degrees or more.*

Became an **adjustment with runs**:

- Device: Bastu AC, heating between 16 and 22 °C during a run, off in between
- Keep Bastu temperature at 16 °C or more
- At most 45 minutes at a time, or 120 inside a stretch the plan calls cheap, with 15 minutes of rest between runs

The AI plans the runs in the cheap hours and marks those hours as cheap. Code strikes a run that is too long, or too
close to the one before, and the switcher ends any run at its limit, whatever a plan says. If the cabin falls under
16 °C with no run planned, code runs the heat pump for 45 minutes by itself and logs why. When someone changes the heat
pump by hand, Grubbling leaves it alone and the plan is made again.

## An agent: a helper with a mission

Agents are not written as instructions. You set one up under Settings → Agents:

- **Mission:** *"Keep an eye on the guest cabin. If its heating runs while nobody is booked, tell me."*
- **Runs:** every evening at 20:00.
- **Tools:** read the home, write a note, notify.

It reads the cabin's devices and writes a line on the timeline. When something is off, it notifies you. It cannot
change anything unless you give it the right to act, per device.

## An agent that keeps the disk from filling up

- **Mission:** *"Keep the disk below 80 %. Each morning, check what fills it. If it is above 80 %, or one entity writes
  far more than the rest, tell me what to turn off or keep for less time. Follow what my notes say I want to keep. When
  you see a kind of data I have not said anything about, such as voltage or signal strength, suggest a note so I can
  say whether I want it."*
- **Runs:** every morning at 07:00.
- **Scope:** the whole home.
- **Tools:** read storage, read the home's memory, suggest a memory note, notify, and disable an entity.

The storage tool measures free space, the rows the recorder writes per day, and, when InfluxDB is set up in the add-on
options, how long InfluxDB keeps its data and which entities send it the most. It only reads. Your answers become
notes such as *"I want voltage kept, for the solar panels"*, and the next run follows them.

With the disable tool, the agent can ask to disable an entity nobody needs. It always asks first, and you approve on the
Home tab. An entity an instruction or the day plan uses is refused. A disabled entity stops writing history, and you can
turn it on again under Settings → Entities in Home Assistant.

The ready-made **Storage keeper** agent does this for you. Add it from the Agents page. It runs every morning at 04:30,
reads the storage and your notes, and asks in two ways: to disable an entity nobody uses, or to clear the history older
than a number of days (the purge tool) for an entity you want to keep. Its summary also writes out the InfluxDB or
`configuration.yaml` change for you to make, since it does not change those itself.

The **Storage** tab shows the same numbers, a "Waiting for your answer" box where you approve or reject, the Storage keeper
and its last run, and one row per entity. Select rows and ask to disable them, or to clear their history, keeping the
number of days you type. A purge cannot be undone.
