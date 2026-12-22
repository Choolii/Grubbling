import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { dayKey, formatClock, formatWhen, hourAndMinute, localToMs, setHomeZone } from "../../src/Grubbling/wwwroot/js/time.js";

beforeEach(() => setHomeZone("Europe/Stockholm"));

test("a time is shown in the home's zone", () => {
  const date = new Date("2026-11-06T05:30:00Z");
  assert.equal(formatClock(date), "06:30");
  assert.deepEqual(hourAndMinute(date), { hour: 6, minute: 30 });
});

test("the day follows the home's midnight, not UTC", () => {
  assert.equal(dayKey(new Date("2026-11-05T23:30:00Z")), "2026-11-06");
});

test("today, tomorrow and yesterday are named", () => {
  const now = new Date("2026-11-06T10:00:00Z");
  assert.equal(formatWhen(new Date("2026-11-06T05:30:00Z"), now), "06:30");
  assert.equal(formatWhen(new Date("2026-11-07T05:30:00Z"), now), "tomorrow 06:30");
  assert.equal(formatWhen(new Date("2026-11-05T05:30:00Z"), now), "yesterday 06:30");
});

test("a local time is right in winter, in summer and after the clocks change", () => {
  assert.equal(localToMs("2026-11-06", "07:00"), Date.parse("2026-11-06T06:00:00Z"));
  assert.equal(localToMs("2026-07-06", "07:00"), Date.parse("2026-07-06T05:00:00Z"));
  assert.equal(localToMs("2026-03-29", "03:30"), Date.parse("2026-03-29T01:30:00Z"));
});
