// The small builders the Agents pages share, so every page looks the same. The pages draw into one place, the agents view.
import { element } from "./dom.js";

// Each Agents page replaces what the last one drew. Nothing else on the page is touched.
export function renderView(...nodes) {
  document.getElementById("agents-view").replaceChildren(...nodes);
}

export function backLink(label, href) {
  const link = element("a", "back-link", label);
  link.href = href;
  return link;
}

// One row that is a link, like the Settings index and the instruction list. The name has a chip on the right. A warning
// row is tinted, so a failed run stands out in the list.
export function rowLink({ href, title, line, chips, warning = false }) {
  const link = element("a", warning ? "agent-row agent-row-warning" : "agent-row");
  link.href = href;

  const main = element("span", "agent-row-main");
  main.append(element("span", "agent-row-name", title), element("span", "agent-row-line", line));

  const side = element("span", "agent-row-chips");
  side.append(...chips);

  link.append(main, side, decorative(element("span", "agent-row-chevron", "›")));
  return link;
}

// The chevron is for looks. The row's text says what it is, so a screen reader skips the chevron.
function decorative(node) {
  node.setAttribute("aria-hidden", "true");
  return node;
}

// A section of a page: a small label, then what it holds.
export function sectionBlock(title, nodes) {
  const node = element("div", "page-section");
  node.append(element("p", "section-label", title), ...nodes);
  return node;
}

// A form field around a control that is not one input, such as a list of rows. The help line sits under it.
export function fieldBlock(caption, help, control) {
  const block = element("div", "form-field");
  block.append(element("span", "form-label", caption), control, element("span", "form-help", help));
  return block;
}

// A checkbox with its caption. The label holds the box, so a click on the caption ticks it.
export function checkBox(caption, checked) {
  const label = element("label", "check-row");
  const box = element("input");
  box.type = "checkbox";
  box.checked = checked;
  label.append(box, element("span", null, caption));
  return { label, box };
}
