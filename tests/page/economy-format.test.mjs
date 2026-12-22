import assert from "node:assert/strict";
import { test } from "node:test";
import { kwhText, moneyText } from "../../src/Grubbling/wwwroot/js/economy-format.js";

test("money has two decimals and its currency", () => {
  assert.equal(moneyText(1.5, "SEK", "Unknown"), "1.50 SEK");
  assert.equal(moneyText(1.5, null, "Unknown"), "1.50");
});

test("an unknown sum is not shown as zero", () => {
  assert.equal(moneyText(null, "SEK", "Unknown"), "Unknown");
  assert.equal(moneyText(0, "SEK", "Unknown"), "0.00 SEK");
});

test("energy has one decimal", () => {
  assert.equal(kwhText(12.34), "12.3 kWh");
});
