import assert from "node:assert/strict";
import { test } from "node:test";
import { parseInline, parseMarkdown, plainText } from "../../src/Grubbling/wwwroot/js/markdown.js";

test("the blocks of an answer are told apart", () => {
  const text = "## Heating\nIt is on.\nSince 05:00.\n- one\n    - inside\n2. two\n\n---\n```yaml\na: **b**\n```\nDone";
  assert.deepEqual(parseMarkdown(text), [
    { type: "heading", text: "Heating" },
    { type: "paragraph", text: "It is on.\nSince 05:00." },
    { type: "list", items: [
      { depth: 0, marker: "•", text: "one" },
      { depth: 1, marker: "•", text: "inside" },
      { depth: 0, marker: "2.", text: "two" }
    ] },
    { type: "rule" },
    { type: "code", text: "a: **b**" },
    { type: "paragraph", text: "Done" }
  ]);
});

test("a table has a head and rows, and a line with a bar is only text", () => {
  assert.deepEqual(parseMarkdown("| Hour | Price |\n|---|---:|\n| 05 | 12 |"), [
    { type: "table", head: ["Hour", "Price"], rows: [["05", "12"]] }
  ]);
  assert.equal(parseMarkdown("on | off")[0].type, "paragraph");
});

test("a code block that is still being written is shown as code", () => {
  assert.deepEqual(parseMarkdown("```\nhalf"), [{ type: "code", text: "half" }]);
});

test("bold, italic and code are found, also inside each other", () => {
  assert.deepEqual(parseInline("a **b `c`** *d*"), [
    { type: "text", text: "a " },
    { type: "bold", parts: [{ type: "text", text: "b " }, { type: "code", text: "c" }] },
    { type: "text", text: " " },
    { type: "italic", parts: [{ type: "text", text: "d" }] }
  ]);
});

test("entity ids, sums and unfinished marks stay as they are", () => {
  for (const text of ["sensor.my_floor_temp", "2 * 3 * 4", "**half", "a_b and c_d"]) {
    assert.deepEqual(parseInline(text), [{ type: "text", text }]);
  }
});

test("a link is text with its address, never something to press", () => {
  assert.deepEqual(parseInline("[here](https://example.com)"), [{ type: "text", text: "here (https://example.com)" }]);
});

test("a preview is one line without marks", () => {
  assert.equal(plainText("**On** now.\n\n- `a`\n- b"), "On now. • a • b");
});
