import assert from "node:assert/strict";
import { test } from "node:test";
import { isLong, splitOutlook } from "../../src/Grubbling/wwwroot/js/headline.js";

test("the first sentence is the headline and the rest follows", () => {
  assert.deepEqual(splitOutlook("Tomorrow is dear. Heat tonight, then rest."), { headline: "Tomorrow is dear.", rest: "Heat tonight, then rest." });
});

test("a number with a decimal and a short form do not end the sentence", () => {
  assert.equal(splitOutlook("Hold 19.5 °C, e.g. In the evening. Then stop.").headline, "Hold 19.5 °C, e.g. In the evening.");
});

test("one sentence has no rest, and an empty outlook gives nothing", () => {
  assert.deepEqual(splitOutlook("A calm day."), { headline: "A calm day.", rest: "" });
  assert.deepEqual(splitOutlook(undefined), { headline: "", rest: "" });
});

test("a long headline is told apart", () => {
  assert.equal(isLong("x".repeat(111)), true);
  assert.equal(isLong("x".repeat(110)), false);
});
