import assert from "node:assert/strict";
import { test } from "node:test";
import { isDark, parseRgb } from "../../src/Grubbling/wwwroot/js/theme.js";

test("Home Assistant's own backgrounds are told apart", () => {
  assert.equal(isDark([17, 17, 17]), true);
  assert.equal(isDark([250, 250, 250]), false);
});

test("a computed colour is read, and an unknown form is not guessed", () => {
  assert.deepEqual(parseRgb("rgb(17, 17, 17)"), [17, 17, 17]);
  assert.deepEqual(parseRgb("color(srgb 1 1 1)"), [255, 255, 255]);
  assert.equal(parseRgb("oklch(0.5 0.1 200)"), null);
});
