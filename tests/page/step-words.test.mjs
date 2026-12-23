import assert from "node:assert/strict";
import { test } from "node:test";
import { stepWords } from "../../src/Grubbling/wwwroot/js/step-words.js";

test("a known tool has words of its own", () => {
  assert.equal(stepWords("get_timeline"), "Reading the timeline");
});

test("a tool without words shows its name", () => {
  assert.equal(stepWords("call_service"), "Call service");
});
