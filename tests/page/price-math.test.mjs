import assert from "node:assert/strict";
import { test } from "node:test";
import { averageBetween, compareWithDay, gridValues, heightOf, mergeSlots, priceScale, slotAt } from "../../src/Grubbling/wwwroot/js/price-math.js";

const HOUR = 3600_000;
const slot = (hour, price, forecast = false) => ({ start: hour * HOUR, end: (hour + 1) * HOUR, price, forecast });
const day = (from, hours, price, forecast) => Array.from({ length: hours }, (_, i) => slot(from + i, price, forecast));

test("the forecast is only added after the published prices", () => {
  const merged = mergeSlots([slot(0, 1), slot(1, 1)], [slot(1, 9, true), slot(2, 2, true)]);
  assert.deepEqual(merged.map(item => [item.price, item.forecast]), [[1, false], [1, false], [2, true]]);
});

test("an average is weighted by time and says how much was covered", () => {
  const found = averageBetween([slot(0, 1), slot(1, 3)], HOUR / 2, 2 * HOUR);
  assert.equal(found.price, (0.5 * 1 + 3) / 1.5);
  assert.equal(found.covered, 1.5 * HOUR);
});

test("the hours are compared with their day, also a day of 23 hours", () => {
  const slots = [...day(0, 2, 3), ...day(2, 21, 1)];
  const found = compareWithDay(slots, { start: 0, end: 2 * HOUR }, { start: 0, end: 23 * HOUR });
  assert.equal(found.during, 3);
  assert.equal(found.whole, (6 + 21) / 23);
  assert.equal(found.basis, "From published prices");
});

test("there is no comparison when a price is missing", () => {
  assert.equal(compareWithDay([slot(0, 1)], { start: 0, end: 2 * HOUR }, { start: 0, end: 24 * HOUR }), null);
  assert.equal(compareWithDay(day(0, 5, 1), { start: 0, end: HOUR }, { start: 0, end: 24 * HOUR }), null);
});

test("a forecast day says so", () => {
  const found = compareWithDay(day(0, 24, 1, true), { start: 0, end: HOUR }, { start: 0, end: 24 * HOUR });
  assert.equal(found.basis, "From the forecast");
});

test("the scale goes below zero only when a price does, and never has no height", () => {
  assert.deepEqual(priceScale([slot(0, 2)]), { low: 0, high: 2 });
  assert.deepEqual(priceScale([slot(0, -1), slot(1, 3)]), { low: -1, high: 3 });
  assert.deepEqual(priceScale([slot(0, 0)]), { low: 0, high: 1 });
  assert.equal(heightOf(0, { low: -1, high: 3 }), 25);
});

test("gridlines are round prices inside the scale", () => {
  assert.deepEqual(gridValues({ low: 0, high: 2.35 }), [1, 2]);
  assert.deepEqual(gridValues({ low: -0.5, high: 1 }), [-0.5, 0.5]);
});

test("a moment outside every slot has no price", () => {
  assert.equal(slotAt([slot(0, 1)], HOUR), null);
  assert.equal(slotAt([slot(0, 1)], 0).price, 1);
});
