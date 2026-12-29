# Changelog

The add-on's version goes up with every build, so Home Assistant notices an update. A release has the same number as the
add-on, with a tag and a section here. Not every version is released, so the numbers can skip.

## 0.54.2, 2026-12-29

- Tapping a notification opens Grubbling also when it was installed from the repository. It only worked for a local copy.

## 0.54.1, 2026-12-28

### A release has the add-on's number

- A release now has the same number as the add-on in Home Assistant.

### The log is in English

- What the AI writes into the log is now in English, like the rest of the log: the day plan and the coming days, the
  agents' notes, notifications and reasons, and the description of a learned price sensor.
- The chat and the questions about an instruction are still in your language, and names and texts you wrote stay as
  they are. Entries already in the log are not translated.

### A slow model gets its full time for the day plan

- The day plan waits as long as the AI provider's timeout under Settings (120 seconds unless you changed it), not a
  fixed 90 seconds.

### Fewer day plans for a place that runs in turns

- A watch on the sensor of a place heated in runs lies at least 1 degree under its floor, so normal heating no longer
  makes a new day plan each time the temperature passes the floor.

### Economy counts switches without an energy sensor, and says what it leaves out

- A switch that runs in turns or waits for cheap hours, and has its power in kW but no energy sensor, is estimated from
  the time it was on. It is marked as estimated.
- The net says how many adjustments are not counted, and **Goals saved** says when no goal has run.

### Home says when your agents wait for you

- A line at the top of Home says how many requests and suggestions from the agents wait, and goes to their card.

### A device that was unavailable gets the call when it comes back

- When a device is still unavailable after the second try, Grubbling sends the call again if the device comes back
  within an hour, unless a newer call, a change by hand or a paused instruction says otherwise.

### A place that runs in turns is planned all day

- The day plan is told when code had to start a heater by itself because the place got too cold, and is asked to plan
  those runs ahead, in cheaper hours.

## v0.1.0-alpha (add-on 0.54.0), 2026-12-25

The first release. Home Assistant can now install Grubbling from GitHub, ready built. It is an alpha: it starts in dry run,
so it shows what it would do and controls nothing until you turn dry run off.

Everything below is part of it, newest first.

### The chat looks more like other AI assistants (0.54.0)

- An answer is plain text in a column that is easy to read, and only your own messages are in bubbles.
- The steps stand above the answer, with how long the agent worked.
- The box grows as you write. One round button sends, and stops the agent while it works.
- Each message can be copied. A button takes you back to the newest message when you have scrolled up.
- A new chat with Grubbling has questions to start with.
- **Chats** lists your earlier chats, so you can open one and read it. It replaces **Show earlier messages**.
- While the agent works you see what it does right now, and the steps it has finished are folded.
- The steps of an answer show in words also when they are long, and Grubbling answers only your newest message.

### The chat is easier to read and answer (0.53.0)

- Answers in the chat show headings, lists, tables, bold text and code. A link shows its address as text and cannot be pressed.
- An agent can ask a question with choices to press. You can always write your own answer instead.
- Each step under an answer opens and shows what was asked for and what came back. A step that did not work says so. The
  details are kept for the newest 30 runs of each agent.
- **New chat** starts again: the agent no longer sees what was said before. It keeps its notes, and the earlier messages are
  still there under **Show earlier messages**.

### Grubbling can make changes from the chat (0.52.0)

- Ask Grubbling in the chat to create, rewrite, switch on or pause an instruction, end a manual override, make the day plan
  again, run an agent, or add a note about the home. When a new instruction needs an answer, you can answer in the chat.
- Nothing happens by itself. Each change is a card that says what will happen, and it is done when you press **Approve**. Then
  Grubbling goes on with what is left. A card waits for 24 hours, and shows on the Home tab too.
- If the instruction has changed since the card was made, nothing is done. The card says so when something did not work.
- If Grubbling is restarted while it works on your message, it goes on after the restart.
- A slow AI model is no longer cut off after three minutes when it drafts for the chat or an MCP client.
- Grubbling still cannot delete anything, change settings or switch a device from the chat.

### Grubbling can look up more in the chat (0.51.0)

- When you chat with Grubbling, it can now find and use the MCP tools that read: costs and savings, goal checks, rule runs,
  manual overrides, the log, the automation behind a rule, and more. MCP does not need to be on.

### The chat works live (0.50.0)

- While an agent answers you on the Messages tab, you see each step it takes and the text as it is written. A **Stop** button
  ends it. The steps stay folded under the reply.
- A chat starts at once, even while another agent is on a scheduled run.
- An answer may take up to 10 minutes and 10,000 characters. Before, it was 2 minutes and 2,000 characters.
- A follow-up question no longer starts from nothing: the agent remembers what it looked up for your last messages.

### Price lines at the right height (0.49.1)

- The lines across the price chart on the Home tab were drawn too high, so prices looked lower than they are. The bars, the
  numbers and the plans were right.

### A new look (0.49.0)

- Every page has a new look, on phone and desktop.
- A new **Agents** tab shows what each agent does.
- The price chart on the Home tab also shows the forecast for the days after the known prices, from
  `GET /api/prices/forecast`.

### One missed AI answer no longer ends the day plan (0.48.0)

- When the AI does not answer, or its answer cannot be used, what is left of the plan before goes on, and the AI is asked again
  after 15 minutes. Before, every change under way was put back at once. The guards still stop a change, and the steps of an
  instruction you edited or paused are dropped.

### Slow raises stay slow (0.47.0)

- A setting that may only go up slowly now does so in every case. Before, a step after an interruption, or going back after a
  lowering, could jump many degrees at once and start an immersion heater. A lowering that must end early, because the house is
  too cold, still goes straight back, and hot water that must be ready in time comes before the pace.
- A guard sensor that loses its reading for less than 15 minutes no longer ends a change that is running.
- Two active instructions that adjust the same device: only the one switched on last is planned and carried out. Before, the AI
  could plan one while the other ran, so nothing happened. The other one is listed under Needs attention.

### A warning before the disk is full (0.46.0)

- When the disk is 90% full or more, Grubbling warns under Needs attention, and again each week until there is room. It also
  warns when a disk that is at least 75% full grew by 5 points or more in a day, most often from backups. The warning goes
  to your phone when `problem_notify_service` is set.

### The day plan sees your solar (0.45.0)

- The AI's day plan is told how much of your own sun is left in each hour, after the home and the goals, so it can charge
  the car or store heat then.
- Goals under a power limit also keep clear of what the day plan switches on, such as a car charger.

### What you really pay, power and solar (0.44)

- **VAT and fees:** Settings → Electricity price has a new part, What you pay. VAT, fees per kWh and an extra weekday daytime
  grid fee are added to the sensor's price, and to the forecast. Without them, nothing changes.
- **Power limit for goals:** goals are planned so their devices do not draw more than this together. The deadline wins when
  both cannot be kept, and the plan says so. It does not measure the rest of the home, so it is not a fuse guard.
- **Solar:** goals can count the solar forecast from Home Assistant's Energy dashboard, after what the home uses itself.
  Your own sun costs what you would have been paid for it, also in the goal checks and on the Economy tab.
- **Rules at sunrise and sunset**, with minutes before or after, and conditions joined with "or".
- MCP: `set_energy_settings` saves the same settings as the page.

### Safer to install (0.43.0)

- **Only Home Assistant's login reaches the page and its API.** Port 8099 now refuses every other caller, such as another
  add-on, with 403. If you use the direct API for testing, turn on the new option `direct_api`.
- An AI decision could never switch its device: its rights were saved in a form the check did not know, so every call was
  refused. If you have one, pause it and resume it once. A service of another kind of device is now refused in the draft.
- `ai_daily_limit`: the most the AI may cost in a day. When it is reached, no AI call is made until the next day (UTC).
- `problem_notify_service`: failed calls and warnings are sent to your phone, at most one message every 15 minutes.
- The add-on options have names and descriptions in Home Assistant, and the add-on has an icon and a Documentation tab.
- The README has screenshots, from a demo home. A link that looks like a button now has its text in the middle.
- A release tag no longer has to match the add-on's version, and pushes to `main` are built and tested.

### A weekly look back (0.42.0)

- Once a week, at 03:00, each active agent that has run at least 3 times since its last look back reads its own recent
  runs: up to 20, with how each ended, the tools it used and what it said. It judges how well they served its mission,
  tidies its notes (merges, corrects and forgets, and adds at most 3 lessons), and may ask you one question.
- A look back can only write its own notes and ask you. It gets no other tools and no rights to act, whatever the agent
  has. It does not count against the agent's runs for the day, and starts no other agent.
- Its summary is the review. The profile shows the newest one under "How it's doing", with a "Look back now" button. A
  look back that failed does not count, so the agent tries again the next night.
- A note you wrote is marked "written by the user" in the agent's prompt, and a look back is told to leave it as it is.

### What the AI was told, and what it wrote (0.41.0)

- A run's page shows the prompt the agent was given, behind a Show prompt button, and what the AI wrote in each turn,
  between the tool calls it came between. Before, only the summary and the calls showed.
- The prompt is kept up to 20000 characters and each thing the AI wrote up to 4000. Only an agent's 5 newest runs keep
  them, since a prompt can be long; an older run keeps its steps and summary, and says its prompt was not kept.
- MCP's `get_agent_run` has them too, as `prompt` and `replies`.

### One page per agent (0.40.0)

- An agent's profile is its one page. It has Run now, Edit, Pause or Resume and Delete, what the agent sees and may
  do, its runs and its notes. Settings → Agents opens the profile, and a run's page goes back to it.
- Each run in the profile shows what it cost, from the model's price, or its tokens when the model has no price. The
  runs list says what the shown runs cost together. A run now keeps the id of its model, so a renamed model keeps its
  price; an older run finds its model by name, when only one model has that name.

### Instruction preview (0.39.0)

- Start a rule or goal in preview from its instruction page. Rules show the actions they would call or the first condition
  that blocked them. Goals show their plan and the outcome of each action when it comes due.
- Preview stays on after a pause and resume. Go live enables device calls for that instruction once add-on dry run is off.

### Handbooks, Grubbling in the chat and Needs attention (0.38)

- Handbooks, under Settings: a handbook ties together the devices and sensors that work as one, such as a heat pump, the
  thermometers that are its real thermostat and the plug that shows whether it heats, each with its role. Its lines say
  what to keep in mind about them. The day plan reads the handbook of each device it plans, and follows it over a
  lesson. New instructions and the agents read the handbooks too, and an instruction's page links to its device's.
- An agent can suggest a line for a handbook with `suggest_handbook`. The Troubleshooter does, when it finds why a device
  did not do what was expected. You add the line with one click.
- Grubbling itself is first in Messages. Ask it what happened, or why, as you would ask a person who knows the home. It
  reads everything and changes nothing, and it may ask the other agents with `ask_agent`. They can never ask it, or
  each other.
- Needs attention, on the Home tab: the questions that wait for your answer, from instructions and agents, and the
  calls and expected outcomes that failed in the last day, until you mark them seen.
- MCP: handbooks can be listed, made, changed and deleted, and their lines added and removed. The Needs attention card,
  the storage summary and clearing an entity's history (after your approval) are MCP tools too (0.38.1).
- Storage tab: "What is saved" lists the devices that write the most, how often each saves a value, about how many MB
  a day, and its share. For a device or one entity you can stop saving its history (the page writes the lines for
  configuration.yaml, and what they save) or ask to disable it. The page says what each choice means (0.38.2).
- A switch can run in turns too, such as a heater on a plug that keeps a cabin warm. The day plan turns it on for runs in
  the cheap hours and off between them, inside the same temperatures and run lengths as a heat pump that runs in turns
  (0.38.3).

### Expected outcomes (0.36)

- Two minutes after each call, code looks whether the device shows what Grubbling asked for: on or off, the mode, or the
  setting. If not, the log says so and Grubbling tries once more. A second miss is logged and left. A device the person
  took in the meantime is not a miss.
- An adjustment can carry an `effect`: a sensor that should show a run or a raise working within a time, such as the
  plug drawing more than 500 W within 5 minutes, or the leaving water rising 2 °C within an hour. The drafter picks it,
  code checks it every time with no AI, and a miss is written in the log. The instruction page shows it.
- An instruction's text may be 3000 characters, up from 1000, so a device with several price levels, its guards and its
  effect fits (0.36.1).
- A ready-made agent, Troubleshooter, starts when a device did not do what was expected: a second miss after a call, or
  an effect that did not show. It reads the instruction, the device and their history, says what most likely went
  wrong, and suggests a changed instruction or a memory note for the user to approve. Suggested instructions may now be
  as long as the user's own (0.37.0).

### Storage tab (0.34)

- The Storage tab opens with a summary: the disk, the writes per day, InfluxDB, and a daily trend of the disk's use. An entity
  the home needs is marked "Needed", and a needed entity the recorder does not keep is shown as a warning.
- A Storage keeper agent, ready-made: once a day it looks at what fills the disk and asks you to disable noisy entities
  nobody uses, or to clear the old history of one you keep. Nothing is removed until you approve.
- Clearing history: an approved request runs the recorder's purge for the days you chose, and dry run only logs it. The
  cleared history cannot be got back.
- Requests are answered on the Storage tab, under "Waiting for your answer", as well as on the Home tab.
- An agent is not asked again about an entity while a request for it waits, or for 30 days after you said no.
- `get_storage` tells the agent which top writers the home needs, and which needed entities the recorder does not keep.
- The recorder's writes are read 50 entities at a time, because Home Assistant refuses a history read that names no
  entity. Before this the tab showed the recorder as "not readable" (0.34.1).
- Two instructions that change the same device can be merged into one from the instruction's page, or with the MCP tool
  `merge_instruction`. Its text goes after the other's, the AI drafts the two as one with the later text winning where
  they disagree, and it is deleted. The merged instruction waits, paused or ready, for you to switch it on.
- A device that runs in turns is switched off over its ceiling even when Grubbling did not switch it on, because a
  device whose thermostat does not work would otherwise heat at full power until someone noticed. A device switched on
  by hand is left alone while the manual override lasts (0.35.1).
- A device that runs in turns goes by the average of its guard sensors, the device's own reading included, so one
  sensor by the heater or in a cold corner does not decide alone. A sensor that is unavailable, or has not reported for
  6 hours, such as one with a flat battery, is left out (0.35.2).
- The Heat model agent also works out how fast the heating warms each building, from the times it was switched on or
  raised, and the day plan uses it to start a pre-heat run early enough (0.35.3).
- The day plan reads the average of a device that runs in turns, the number code goes by. Before, one warm sensor over
  the ceiling made the AI plan no runs, and the sauna cabin stayed cold. Each guard sensor also says when it last
  reported, and one silent for 6 hours is marked stale and left out of the average (0.35.4).
- A device that runs in turns is switched on with its own `set_hvac_mode` call, and then given its setting. Some
  integrations, such as Electrolux, ignored the mode inside `set_temperature`, so a planned run never started (0.35.5).

### MCP clients

- Several MCP clients, each with its own name and token, such as one per assistant. A client can get a new token or be
  removed without the others noticing, and the page shows when each last connected. Only a hash of each token is kept.
  A token made before this keeps working as the client "Earlier token".
- Two MCP tools that only read: `list_agents` (the agents and their latest run) and `get_memory` (the home's memory
  notes and the suggestions still waiting), so an assistant can help tidy up.
- The MCP tools mirror the web page: what the page shows and does, an MCP client can read and do too. Each tool calls
  the page's own API, so it gets the same checks. A client only reads until you tick "May change" for it, and each
  change it makes shows on the timeline under its name. Left out on purpose: AI providers and models, MCP's own
  settings, and approving an agent's device actions.
- An MCP tool's optional fields can be left out. Before, a tool such as `create_instruction` failed when they were.
- A "Plan again now" button on the Home tab makes the day plan at once, after a change, instead of within 15 minutes. MCP has it as `remake_day_plan`.
- An Economy tab shows what the AI cost and how often it was called, per day, job and model, and what the goals saved, with the net. Each AI model can have a price per million tokens; without one, the cost shows as unknown. MCP has it as `get_economy`.
- A device can have an energy sensor. Once a day Grubbling reads yesterday's energy of each adjusted device that has one, and the Economy tab shows what it cost against the same energy at the day's average price: how well its use was timed. The net includes it.
- The Economy tab shows the AI usage and cost per agent too. MCP's `get_economy` has it as `perAgent`.
- An agent's suggestion on the Home tab, and a review's suggestion under Yesterday, keep the card's full width, with
  their buttons under the text. Before, the buttons squeezed the text into a narrow column.
- A Messages tab: chat with each agent like in a messaging app. An agent answers with its own tools, never acting on a
  device directly from a chat, and it can ask you questions from any run. Each agent has its own memory, up to 20 notes
  of 1000 characters, that it reads on every run and keeps itself. An agent's profile shows who it is and what it knows,
  and you can edit, delete or add its notes. MCP has the notes and the messages too.
- A device that runs in turns can have a ceiling: a run ends as soon as a guard sensor is over it, and no run starts
  while one is. The room's own sensors then work as the thermostat, for a device whose own thermostat does not work,
  such as a portable heat pump that heats at full power whatever it is set to. The instruction card says what the runs do.
- An agent's suggestions show as cards in its chat too, with the same buttons as on the Home tab. The agent is told
  which of its suggestions you saved, drafted or dismissed in the last 7 days, so it does not suggest them again.
- Something that may wait: an adjustment can be a switch that needs an amount in each period, in kWh from an energy
  meter or in hours on, such as an EV charger that needs about 40 kWh a week or a pool pump that runs 6 hours a day.
  The day plan picks the cheapest hours and, with the look at the coming days, waits for a cheaper day when there is
  room. Code counts what is done, turns the switch off when the amount is reached, and turns it on by itself when the
  period would otherwise end short. The instruction's card shows how much is done.
- The AI looks at the coming days once a day, and again when tomorrow's prices come: each day from today to the end of
  the price forecast is cheap, normal or expensive, with a note, and marked unsure when the forecast is. The Home tab
  shows it as "Days ahead", the timeline logs it, and MCP has it as `get_days_ahead`. The day plan reads it, to judge
  whether to act today or wait for a cheaper day, and it reads the earlier plan's outlook too.
- A day plan made again, such as the new day's plan at midnight, reads the steps of the plan before it that have not
  ended, and goes on with them unless something gives a reason to change. Before, each plan started from nothing, so a
  pre-heat under way at midnight was dropped.
- The examples in the day plan and lesson prompts no longer use an instruction id that a real home can have. The AI copied it
  once and put a heat pump's steps on another instruction, so they were all struck.
- A day plan step that ends at midnight is kept when the AI writes the end as "24:00" or as the next day's date. Before,
  such a step was struck, and the night's later steps with it.

### Outdoor forecast, heat models and ready-made agents

- The day plan reads the outdoor temperature for the next 36 hours from Home Assistant's weather entity, so it can
  judge how much heat the house will lose in a cold night.
- Ready-made agents on the Agents page, written for any home and added with one click:
  - "Home layout" finds out once a week which buildings and rooms the home has, how each is heated and which sensors
    are where, and suggests it as notes for the home's memory.
  - "Heat model" works out each night how fast each building loses heat and how much a pre-heat helps.
- A heat model per building, such as a house and a guest cabin. The day plan reads each one, and the home's memory
  notes, to match an adjustment to its building.
- An upper temperature limit for an adjustment: it is never raised while a guard sensor is over it, and a raise that is
  running ends, so a pre-heat cannot make the home too warm. Code holds it, whatever the plan says.
- An agent can start when another agent finishes a run, so the heat model can follow the home layout. Agents that would
  start each other in a circle are refused.
- Agent tools for the weather forecast, and for reading and writing the heat models.

### Number settings and slow raises

- A `number` in °C, such as a heat pump's offset, is shown to the AI with its value and range, and an adjustment can
  change it with `number.set_value`.
- An adjustment can go up slowly, such as one degree every 20 minutes, so a pre-heat does not start a heat pump's
  immersion heater. The day plan writes the raise in advance as back-to-back steps, and code strikes any step that
  rises faster. Going back down is immediate.
- Guard sensors without a temperature limit are allowed. They stop nothing, but the day plan reads and watches them, so
  a night that turns warmer or colder makes a new plan.

### On when expensive

- An adjustment can be a switch or input_boolean that is on while electricity is expensive, such as a high price mode.
  The day plan finds the expensive stretches and sharp peaks in the day's prices, keeping to a price limit the user
  named, and turns the switch on for them. Code holds each step to a stretch the plan marks as expensive, and only
  turns off a switch it turned on itself.

### Runs (0.27)

- An adjustment can run in turns: the day plan switches a climate device on for runs in the cheap hours and off in
  between, to keep a room at or above a temperature. Each run has a limit, longer inside a stretch the plan calls cheap,
  and a rest after it. The switcher keeps the limit whatever a plan says.
- Under the temperature with no run planned, code starts one run of the normal length by itself.
- A change by hand to an adjustment's device makes the day plan again.

### Storage (0.26)

- A storage tool for agents: free disk space, the recorder's rows per day, and InfluxDB's retention and points per day,
  with the entities that write the most. It only reads. An agent with it suggests what to turn off or keep for less
  time, and follows what the home's memory says you want to keep.
- Optional `influx_*` add-on options, so the tool can read InfluxDB.
- A disable tool for agents: it asks to disable an entity the home does not need, and disables it only after you
  approve. Entities an instruction or the day plan uses are refused, and dry run only logs it.

### Agents (0.21–0.24)

- Agents: an AI with a mission, a model, a schedule (time and weekdays, or cron) and events to start on.
- A toolkit at levels: read, write a note, notify, suggest, and act.
- Acting on a device needs a right per agent and per device. Otherwise the agent asks, and you approve on the Home tab.
- The five built-in AI jobs (drafting, day plan, review, getting to know the home, price sensors) shown as built-in
  agents, where you pick their model.

### The day plan (0.15–0.25)

- A third kind of instruction, the adjustment: "change a device when electricity is expensive, within limits".
- The AI plans the day from today's and tomorrow's prices. Code checks the plan, guards the hard limits, and runs it.
- The plan watches what would make it wrong, and is made again when that happens.
- Price bands on the chart, an outlook on Home, and a check per lowering on the timeline.
- Lessons per adjustment after each daily review, which the next plan reads.
- An optional price forecast for the days after the published prices (SpotNord, chosen by price area in Settings). The
  plan reads it as a hint about the coming days, never as exact prices.

### Living with it at home (0.7–0.19)

- Any price sensor: the AI learns how to read it once, and code applies it every day.
- An AI model per task, a daily review, a timeline, and limits.
- Getting to know the home: the AI looks through the devices once and asks about what it cannot work out.
- Home, Instructions, History and Settings as the four tabs.
- Device settings and real protection.

### The first milestones (0.1–0.6)

- M0: the add-on skeleton, talking to Home Assistant.
- M1: the home model (devices, rooms, memory).
- M2: text to rules and goals, with questions when something is missing.
- M3: the executor, with retries, manual overrides and a log.
- M4: the planner for goals, re-planning on new prices.
- M5: the web panel.
- M6: several AI providers set up in the panel.
- Rules run as Home Assistant automations that Grubbling owns and checks.
