import assert from "node:assert/strict";
import { test } from "node:test";
import { shortArguments } from "../../src/Grubbling/wwwroot/js/agent-text.js";

test("a step shows the values of its arguments", () => {
  assert.equal(shortArguments('{"entityId":"sensor.a","hours":24}'), "sensor.a, 24 h");
});

test("arguments that were cut show their values too, not JSON", () => {
  assert.equal(shortArguments('{"entityId":"sensor.a","text":"It is \\"warm\\" in the ca (cut)'), 'sensor.a, It is "warm" in the ca (cut)');
  assert.equal(shortArguments("not JSON"), "not JSON");
});
