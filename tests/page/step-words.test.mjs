import assert from "node:assert/strict";
import { test } from "node:test";
import { stepsTitle, stepWords } from "../../src/Grubbling/wwwroot/js/step-words.js";

test("a known tool has words of its own", () => {
  assert.equal(stepWords("get_timeline"), "Reading the timeline");
});

test("a tool without words shows its name", () => {
  assert.equal(stepWords("call_service"), "Call service");
});

test("the line above a reply says how long the agent worked", () => {
  const steps = [{ failed: false }, { failed: true }];
  assert.equal(stepsTitle(steps, 12), "Worked for 12 s · 2 steps, 1 did not work");
  assert.equal(stepsTitle(steps, 125), "Worked for 2 min 5 s · 2 steps, 1 did not work");
  assert.equal(stepsTitle(steps, 0), "Worked for 1 s · 2 steps, 1 did not work");
});

test("an older reply has steps but no time", () => {
  assert.equal(stepsTitle([{ failed: false }]), "1 step");
  assert.equal(stepsTitle([{ failed: false }], null), "1 step");
});
