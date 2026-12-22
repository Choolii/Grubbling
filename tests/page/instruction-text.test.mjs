import assert from "node:assert/strict";
import { test } from "node:test";
import { conditionText, triggerLine } from "../../src/Grubbling/wwwroot/js/instruction-text.js";

test("a sun trigger names the sun and how far from it", () => {
  assert.equal(triggerLine({ type: "sunset" }), "At sunset every day");
  assert.equal(triggerLine({ type: "sunrise", offsetMinutes: 15 }, 1), "Or at 15 min after sunrise every day");
  assert.equal(triggerLine({ type: "sunset", offsetMinutes: -30, days: ["sat", "sun"] }), "At 30 min before sunset on weekends");
});

test("an any condition joins its alternatives with or", () => {
  const night = { type: "time_between", after: "22:00", before: "06:00" };
  const cold = { type: "time_between", after: "12:00", before: "13:00" };
  assert.equal(conditionText({ type: "any", anyOf: [night, cold] }), "the time is between 22:00 and 06:00 or the time is between 12:00 and 13:00");
});
