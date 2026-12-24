import assert from "node:assert/strict";
import { test } from "node:test";
import { countWords } from "../../src/Grubbling/wwwroot/js/message-composer.js";

test("the count shows only close to the limit", () => {
  assert.equal(countWords(1799), "");
  assert.equal(countWords(1800), "1800/2000");
});
