import assert from "node:assert/strict";
import { test } from "node:test";
import { isOver, planItems } from "../../src/Grubbling/wwwroot/js/plan-items.js";
import { setHomeZone } from "../../src/Grubbling/wwwroot/js/time.js";

setHomeZone("UTC");

const heater = "switch.water_heater";
const at = clock => `2026-01-10T${clock}:00+00:00`;
const nowMs = Date.parse(at("10:00"));
const step = fields => ({ instructionId: "a1", entityId: "climate.pump", date: "2026-01-10", start: "12:00", end: "14:00", value: 19, reason: "Dear", turnsOn: false, ...fields });
const call = (service, clock, fields = {}) => ({ id: clock, instructionId: "g1", entityId: heater, atUtc: at(clock), service, reason: `${service} ${clock}`, ...fields });

const items = fields => planItems({ actions: [], steps: [], goals: [], instructions: [], nameOf: id => id, nowMs, ...fields });
const adjusted = adjustment => [{ id: "a1", adjustment }];

test("a step is a lowering or a raise only when the normal setting is known", () => {
  const [lower] = items({ steps: [step({})], instructions: adjusted({ normalValue: 21 }) });
  const [raise] = items({ steps: [step({ value: 23 })], instructions: adjusted({ normalValue: 21 }) });
  const [unknown] = items({ steps: [step({})], instructions: adjusted({ normalValue: null }) });

  assert.deepEqual([lower.direction, lower.title], ["hold", "Lower to 19\u00a0°C"]);
  assert.deepEqual([raise.direction, raise.title], ["use", "Raise to 23\u00a0°C"]);
  assert.deepEqual([unknown.direction, unknown.title], ["use", "Set to 19\u00a0°C"]);
  assert.equal(unknown.source.type, "plan");
});

test("switching on holds back only when the instruction saves power that way", () => {
  const [saving] = items({ steps: [step({ turnsOn: true })], instructions: adjusted({ onWhenExpensive: true }) });
  const [charging] = items({ steps: [step({ turnsOn: true })], instructions: adjusted({ quota: {} }) });
  assert.equal(saving.direction, "hold");
  assert.equal(charging.direction, "use");
});

test("a turn_on and turn_off become one run with the turn_on's reason", () => {
  const [run] = items({
    actions: [call("switch.turn_on", "11:00"), call("switch.turn_off", "13:00")],
    goals: [{ instructionId: "g1" }],
    instructions: [{ id: "g1", summary: "Hot water" }]
  });
  assert.equal(run.reason, "switch.turn_on 11:00");
  assert.deepEqual(run.source, { type: "goal", name: "Hot water" });
});

test("a run that is under way takes its reason from the goal's block", () => {
  const goals = [{ instructionId: "g1", blocks: [{ startUtc: at("09:00"), endUtc: at("11:00"), reason: "Cheapest" }] }];
  const [run] = items({ actions: [call("switch.turn_off", "11:00")], goals });
  assert.equal(run.running, true);
  assert.equal(run.reason, "Cheapest");
});

test("other calls are single moments, and items come in time order", () => {
  const list = items({
    actions: [call("climate.set_temperature", "15:00", { data: { temperature: 23 } })],
    steps: [step({})]
  });
  assert.deepEqual(list.map(item => item.kind), ["step", "action"]);
  assert.equal(list[1].title, "Set to 23\u00a0°C");
  assert.equal(isOver(list[1], nowMs), false);
  assert.equal(isOver(list[0], Date.parse(at("14:00"))), true);
});
