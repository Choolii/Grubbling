// The page is built with createElement and textContent only. Text from the AI, the user or Home Assistant is never
// parsed as HTML, so it cannot inject markup.

export function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) {
    node.className = className;
  }

  if (text !== undefined) {
    node.textContent = text;
  }

  return node;
}

export function chip(text, tint) {
  return element("span", `chip chip-${tint}`, text);
}

// One line of a list: a title, an optional second line, and an optional node on the right, such as a chip.
export function row(title, secondary, side) {
  const node = element("div", "row");
  const main = element("div", "row-main");
  main.append(element("div", "row-title", title));
  if (secondary) {
    main.append(element("div", "row-secondary", secondary));
  }

  node.append(main);
  if (side) {
    node.append(side);
  }

  return node;
}

// A row whose buttons go under the text instead of beside it, for a long text in a narrow card.
export function stackedRow(title, secondary, side) {
  const node = row(title, secondary, side);
  node.classList.add("row-stacked");
  return node;
}

// A button that runs onClick. Its type is "button", so it never submits a form around it.
export function button(label, onClick) {
  const node = element("button", "button", label);
  node.type = "button";
  node.addEventListener("click", onClick);
  return node;
}

// A short message to show in place of the content. The full error goes to the console, so nothing fails silently.
export function problemFrom(error) {
  console.error(error);
  return element("p", "notice notice-error", error.message);
}
