import assert from "node:assert/strict";
import { test } from "node:test";
import { runsPerDevice } from "../../src/Grubbling/wwwroot/js/run-blocks.js";

const heater = "switch.water_heater";
const now = at("10:00");

test("a turn_on and its turn_off become one block", () => {
  const runs = runsPerDevice([action(heater, "turn_on", "11:00"), action(heater, "turn_off", "13:00")], now);
  assert.deepEqual(runs, [{ entityId: heater, blocks: [{ start: at("11:00"), end: at("13:00") }] }]);
});

test("a turn_off without a turn_on is a run that is already going", () => {
  const [run] = runsPerDevice([action(heater, "turn_off", "11:00")], now);
  assert.deepEqual(run.blocks, [{ start: now, end: at("11:00") }]);
});

test("a turn_on without a turn_off runs past the chart", () => {
  const [run] = runsPerDevice([action(heater, "turn_on", "11:00")], now);
  assert.deepEqual(run.blocks, [{ start: at("11:00"), end: null }]);
});

test("each device gets its own blocks", () => {
  const runs = runsPerDevice([
    action(heater, "turn_on", "11:00"),
    action("switch.pump", "turn_on", "11:30"),
    action(heater, "turn_off", "12:00"),
    action("switch.pump", "turn_off", "12:30")
  ], now);

  assert.deepEqual(runs.map(run => run.blocks.length), [1, 1]);
  assert.equal(runs[1].blocks[0].start, at("11:30"));
});

function action(entityId, verb, clock) {
  return { entityId, service: `switch.${verb}`, atUtc: new Date(at(clock)).toISOString() };
}

function at(clock) {
  return Date.parse(`2026-11-06T${clock}:00Z`);
}
