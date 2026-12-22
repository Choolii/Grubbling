import test from "node:test";
import assert from "node:assert/strict";
import { readSimpleCron } from "../../src/Grubbling/wwwroot/js/cron-words.js";
import { scheduleWords } from "../../src/Grubbling/wwwroot/js/agent-text.js";

const words = cron => scheduleWords([], [], undefined, cron);

test("a time every day, or on some days, reads like a time row", () => {
  assert.equal(words("30 2 * * *"), "Every day 02:30");
  assert.equal(words("0 3 * * 1"), "Mon 03:00");
  assert.equal(words("0 7 * * 1-5"), "Weekdays 07:00");
  assert.equal(words("15 9 * * 0,6"), "Weekends 09:15");
});

test("an even step reads as an interval", () => {
  assert.equal(words("*/15 * * * *"), "Every 15 minutes");
});

test("anything else keeps the cron", () => {
  for (const cron of ["*/15 6-21 * * 1-5", "*/45 * * * *", "0 3 1 * *", "0 3 * * MON", "0 25 * * *", "0 3 * * 5-1"]) {
    assert.equal(readSimpleCron(cron), null);
    assert.equal(words(cron), `cron ${cron}`);
  }
});
