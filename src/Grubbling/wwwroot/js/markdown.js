// Turns the Markdown an AI writes into parts: headings, paragraphs, lists, tables, code and rules, with bold, italic and
// code inside them. Only what a chat answer needs. Pure, so the tests can read the parts. markdown-node.js draws them.

const HEADING = /^#{1,6}\s+(.+?)\s*#*$/;
const RULE = /^\s*([-*_])(\s*\1){2,}\s*$/;
const FENCE = /^\s*`{3}/;
const LIST_ITEM = /^(\s*)([-*+]|\d{1,3}[.)])\s+(.*)$/;
const TABLE_LINE = /^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$/;

// `code`, **bold**, *italic*, _italic_ and [text](address). An underscore inside a word is part of the word, as in an entity id.
const INLINE = /`([^`]+)`|\*\*(\S(?:.*?\S)?)\*\*|(?<![\w*])\*(\S(?:[^*]*?\S)?)\*(?![\w*])|(?<!\w)_(\S(?:[^_]*?\S)?)_(?!\w)|\[([^\]]+)\]\(([^)\s]+)\)/gs;

export function parseMarkdown(text) {
  const lines = text.replace(/\r\n/g, "\n").split("\n");
  const blocks = [];
  let index = 0;
  while (index < lines.length) {
    const { block, next } = readBlock(lines, index);
    if (block) {
      blocks.push(block);
    }

    index = next;
  }

  return blocks;
}

function readBlock(lines, index) {
  const line = lines[index];
  if (line.trim() === "") {
    return { block: null, next: index + 1 };
  }

  if (FENCE.test(line)) {
    return readCode(lines, index);
  }

  const heading = HEADING.exec(line);
  if (heading) {
    return { block: { type: "heading", text: heading[1] }, next: index + 1 };
  }

  if (RULE.test(line)) {
    return { block: { type: "rule" }, next: index + 1 };
  }

  if (LIST_ITEM.test(line)) {
    return readList(lines, index);
  }

  return startsTable(lines, index) ? readTable(lines, index) : readParagraph(lines, index);
}

// A fence that is not closed yet runs to the end, since the text may still be coming.
function readCode(lines, index) {
  let end = index + 1;
  while (end < lines.length && !FENCE.test(lines[end])) {
    end += 1;
  }

  return { block: { type: "code", text: lines.slice(index + 1, end).join("\n") }, next: end + 1 };
}

// Each item keeps the marker the AI wrote, so its numbers stay right when a list is split by other text.
function readList(lines, index) {
  const items = [];
  let next = index;
  while (next < lines.length && lines[next].trim() !== "") {
    const match = LIST_ITEM.exec(lines[next]);
    if (match) {
      items.push({ depth: depthOf(match[1]), marker: /\d/.test(match[2]) ? match[2] : "•", text: match[3] });
    } else if (/^\s/.test(lines[next])) {
      // An indented line goes on with the item above it.
      items.at(-1).text += `\n${lines[next].trim()}`;
    } else {
      break;
    }

    next += 1;
  }

  return { block: { type: "list", items }, next };
}

function depthOf(indent) {
  const spaces = indent.replace(/\t/g, "    ").length;
  return Math.min(3, Math.ceil(spaces / 4));
}

function startsTable(lines, index) {
  const below = lines[index + 1];
  return lines[index].includes("|") && below !== undefined && below.includes("|") && TABLE_LINE.test(below);
}

function readTable(lines, index) {
  let next = index + 2;
  while (next < lines.length && lines[next].includes("|")) {
    next += 1;
  }

  const rows = lines.slice(index + 2, next).map(cellsOf);
  return { block: { type: "table", head: cellsOf(lines[index]), rows }, next };
}

function cellsOf(line) {
  return line.trim().replace(/^\|/, "").replace(/\|$/, "").split("|").map(cell => cell.trim());
}

// A paragraph ends at an empty line, or where another kind of block starts.
function readParagraph(lines, index) {
  let next = index + 1;
  while (next < lines.length && !startsBlock(lines, next)) {
    next += 1;
  }

  return { block: { type: "paragraph", text: lines.slice(index, next).join("\n") }, next };
}

function startsBlock(lines, index) {
  const line = lines[index];
  return line.trim() === "" || [FENCE, HEADING, RULE, LIST_ITEM].some(pattern => pattern.test(line)) || startsTable(lines, index);
}

// The pieces of one text: { type, text } for plain text and code, and { type, parts } for bold and italic. A link shows
// its address as text and cannot be pressed, since the AI may repeat an address from a device or a web page.
export function parseInline(text) {
  const parts = [];
  let end = 0;
  for (const match of text.matchAll(INLINE)) {
    addText(parts, text.slice(end, match.index));
    parts.push(inlinePart(match));
    end = match.index + match[0].length;
  }

  addText(parts, text.slice(end));
  return parts;
}

function addText(parts, text) {
  if (text !== "") {
    parts.push({ type: "text", text });
  }
}

function inlinePart([, code, bold, star, underscore, label, address]) {
  if (code !== undefined) {
    return { type: "code", text: code };
  }

  if (bold !== undefined) {
    return { type: "bold", parts: parseInline(bold) };
  }

  if (label !== undefined) {
    return { type: "text", text: label === address ? address : `${label} (${address})` };
  }

  return { type: "italic", parts: parseInline(star ?? underscore) };
}

// The text without its marks on one line, for a preview.
export function plainText(text) {
  return parseMarkdown(text).map(blockText).join(" ").replace(/\s+/g, " ").trim();
}

function blockText(block) {
  if (block.type === "list") {
    return block.items.map(item => `${item.marker} ${inlineText(item.text)}`).join(" ");
  }

  if (block.type === "table") {
    return [block.head, ...block.rows].map(row => row.map(inlineText).join(", ")).join("; ");
  }

  return block.type === "code" ? block.text : inlineText(block.text ?? "");
}

function inlineText(text) {
  return parseInline(text).map(partText).join("");
}

function partText(part) {
  return part.text ?? part.parts.map(partText).join("");
}
