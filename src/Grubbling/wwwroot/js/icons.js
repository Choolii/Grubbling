// The small icons of the chat's buttons. They take the colour of the text around them.
const SVG = "http://www.w3.org/2000/svg";

const PATHS = {
  send: "M12 19V5M5 12l7-7 7 7",
  stop: "M7 7h10v10H7z",
  new: "M12 5v14M5 12h14",
  history: "M12 7v5l3 2M4 12a8 8 0 1 0 2.5-5.8M4 4v4h4",
  down: "M12 5v14M5 12l7 7 7-7",
  copy: "M9 9h11v11H9zM5 15H4V4h11v1",
  check: "M5 12l5 5 9-10"
};

export function iconNode(name) {
  const icon = document.createElementNS(SVG, "svg");
  icon.setAttribute("class", `icon icon-${name}`);
  icon.setAttribute("viewBox", "0 0 24 24");
  icon.setAttribute("aria-hidden", "true");

  const path = document.createElementNS(SVG, "path");
  path.setAttribute("d", PATHS[name]);
  icon.append(path);
  return icon;
}

// A button that shows only an icon. The label is what a screen reader says and what the tooltip shows.
export function iconButton(name, label, className, onClick) {
  const button = document.createElement("button");
  button.type = "button";
  button.className = className;
  button.title = label;
  button.setAttribute("aria-label", label);
  button.append(iconNode(name));
  button.addEventListener("click", onClick);
  return button;
}
