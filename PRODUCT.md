# Grubbling — product spec

Read this before every change. If a change does not move the current milestone forward, don't make it.

## What it is

A Home Assistant add-on that lets you describe, in plain text, how you want your home to behave.

The AI turns your text into structured rules and goals. Grubbling checks them, schedules them,
and runs them. The AI comes back on a schedule, or when something changes, to adjust the plan.

Example: *"Keep the water hot for showers at 06:30 and 18:00, as cheaply as possible."*
Electricity is expensive today, but tomorrow is worse, so Grubbling heats more today.

## The core loop

```
Your text  →  AI drafts rules/goals  →  Validate  →  Schedule  →  Execute  →  Log
               (asks questions if        (entities    (triggers,    (calls HA    (shown in UI,
                information is missing)   exist? safe?  daily plan)   services)    feeds memory)
                                          conflicts?)
```

Two kinds of things come out of your text:

1. **Rules** — fixed "when X, do Y". Compiled once into a trigger + action. No AI at run time.
2. **Goals** — "achieve X, as cheaply as possible". The planner re-plans them on a schedule and on
   events (new prices around 13:15, every morning, a manual override, a device plugged in).
   The planner uses a solver for the math. The AI decides *what* matters; code decides *when*.

## Principles

- **AI drafts, code executes.** The AI never calls a device directly at run time.
- **AI learns once, code repeats.** No code per integration. The AI looks at what the home has (such as a price sensor)
  and writes a small recipe of plain data. Code proves it, the user sees a preview, and from then on code applies it
  every day. If it breaks because an integration changed, Grubbling learns it again by itself and says so in the log.
- **Every action has a reason** the user can read in one line.
- **Manual overrides win.** If you change something by hand, Grubbling backs off.
- **Nothing runs silently.** Every skip, error and action shows up in the log.
- **Bring your own LLM.** OpenAI-compatible APIs and Ollama.

## Rules run as Home Assistant automations

- Rules keep running while Grubbling is stopped or updating, because each one is an automation in Home Assistant.
- Manual changes do not hold back rules. Only goals back off when you change a device by hand.
- A state rule does not fire when a device comes back from unavailable, or when Home Assistant restarts.

## Non-goals (until v0.1 is released)

- No cloud service, billing, accounts, multi-tenancy or signup.
- No support for platforms other than Home Assistant.
- No incident playbooks, rollout guides or policy documents.
- No plugin system or generic frameworks "for later".

## Milestones

- [x] **M0 — Skeleton.** One app that builds, runs as an add-on, talks to Home Assistant (read states, call services), has a health endpoint and tests.
- [x] **M1 — Home model.** Devices, rooms, which loads can be shifted in time, power use, home memory.
- [x] **M2 — Authoring.** Text → rule/goal with a clarifying dialog. Validation.
- [x] **M3 — Executor and log.** Timed actions, retries, manual-override handling.
- [x] **M4 — Planner.** One goal type (water heater) end to end, with re-plan triggers and a price solver.
- [x] **M5 — UI.** "Today" timeline and "Instructions" view.
- [x] **M6 — AI providers.** Several OpenAI-compatible providers set up in the UI, one default, a test button. Each instruction remembers which one drafted it.
- [ ] **M7 — Live at home** for a few weeks, then release v0.1 alpha.
  Part of it: a new look on every page, phone and desktop.
  Also part of it: the chat with Grubbling works like a good AI assistant, in three steps. First it works live: the steps
  show as they happen, and the user can stop it. Then it can use the MCP tools. Last, it can make changes, each one
  approved by the user in the chat. It never switches a device itself.

**Current milestone: M7**

## Code style

Code should be easy for a human to read. No showing off.

- **Small files.** Aim for under 200–300 lines. Split by what the code *does*.
- **Small functions** that do one thing, with a name that says what.
- **Air.** Blank lines between steps. Return early instead of nesting.
- **One idea per line.** No clever one-liners or long LINQ chains.
- **Plain names.** `WaterHeaterGoal`, `PlanForToday` — not `IIntentResolutionStrategyFactory`.
- **No interface** unless there are two real implementations today.
- **No speculative code.** Build what the current milestone needs.
- **Comments explain why**, not what.
- **No silent `catch`.** Handle the error or log it.
- **The test:** if you can't understand a piece of code within a minute after a month away, simplify it.

## Layout

```
src/Grubbling/           The add-on app (one project, folders by feature)
  HomeAssistant/        Talking to Home Assistant
  Llm/                  LLM providers (OpenAI-compatible, Ollama)
  Storage/              Saving JSON files safely
  HomeModel/            Devices, rooms, memory            (M1)
  Rules/                Rules, goals, validation           (M2)
  Executor/             Running actions                    (M3)
  Planner/              Re-planning goals                  (M4)
  DayPlans/             The AI's plan for the day, checked and run by code
  Prices/               Reading any price sensor, and the forecast
  Agents/               Small AI helpers with a mission and tools
  Reviews/, Timeline/   What happened, and why
  Mcp/                  The optional MCP endpoint
  Web/                  API endpoints                      (M5)
  wwwroot/              The page: plain HTML, CSS and JavaScript modules
tests/Grubbling.Tests/   Tests, same folders as src
tests/page/             Tests of the page's scripts
addon/                  Home Assistant add-on files
```
