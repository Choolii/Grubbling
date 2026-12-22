import assert from "node:assert/strict";
import { test } from "node:test";
import { goalCheckLines } from "../../src/Grubbling/wwwroot/js/goal-checks.js";

// Just enough of a browser: a goal's lines are read from the API and written as text.
const check = { deadlineUtc: "2026-11-06T05:00:00Z", met: true, averagePrice: 0.2, bestAveragePrice: 0.2, cost: 0.4, unit: "SEK/kWh" };

async function priceLine(countsSun) {
  globalThis.document = { createElement: () => ({}) };
  globalThis.fetch = async () => new Response(JSON.stringify([{ ...check, countsSun }]), { headers: { "content-type": "application/json" } });
  const lines = await goalCheckLines("a", Date.parse(check.deadlineUtc));
  return lines.at(-1).textContent;
}

test("a check that counts the sun says so after its prices", async () => {
  assert.equal(await priceLine(true), "avg 0.20 · cost 0.40 SEK, best 0.20 SEK/kWh, with your solar");
  assert.equal(await priceLine(false), "avg 0.20 · cost 0.40 SEK, best 0.20 SEK/kWh");
});
