// Draws an answer the AI wrote in Markdown. Every text goes in as text, never as HTML (see dom.js).
import { element } from "./dom.js";
import { parseInline, parseMarkdown } from "./markdown.js";

export function markdownNode(text) {
  const node = element("div", "markdown");
  node.append(...parseMarkdown(text).map(blockNode));
  return node;
}

function blockNode(block) {
  switch (block.type) {
    case "heading":
      return withInline(element("div", "markdown-heading"), block.text);
    case "rule":
      return element("hr");
    case "code":
      return element("pre", "", block.text);
    case "list":
      return listNode(block.items);
    case "table":
      return tableNode(block);
    default:
      return withInline(element("p"), block.text);
  }
}

function listNode(items) {
  const list = element("ul");
  for (const item of items) {
    const row = element("li");
    row.style.setProperty("--depth", item.depth);
    row.append(element("span", "markdown-marker", item.marker), withInline(element("span"), item.text));
    list.append(row);
  }

  return list;
}

// The table scrolls sideways in a box of its own, so a wide one does not push the chat off a phone.
function tableNode({ head, rows }) {
  const table = element("table");
  table.append(rowNode(head, "th"), ...rows.map(row => rowNode(row, "td")));
  const box = element("div", "markdown-table");
  box.append(table);
  return box;
}

function rowNode(cells, tag) {
  const row = element("tr");
  row.append(...cells.map(cell => withInline(element(tag), cell)));
  return row;
}

function withInline(node, text) {
  node.append(...parseInline(text).map(partNode));
  return node;
}

function partNode(part) {
  if (part.type === "text") {
    return document.createTextNode(part.text);
  }

  if (part.type === "code") {
    return element("code", "", part.text);
  }

  const node = element(part.type === "bold" ? "strong" : "em");
  node.append(...part.parts.map(partNode));
  return node;
}
