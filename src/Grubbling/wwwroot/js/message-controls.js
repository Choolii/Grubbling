// Small controls the Messages pages share: a text box with its character count, and a plain button.
import { element } from "./dom.js";

// A text box that stops at maxLength, with the characters used under it, such as "12/2000".
export function countedBox({ maxLength, placeholder, rows, value = "" }) {
  const wrap = element("div", "counted-box");
  const box = element("textarea", "field");
  box.rows = rows;
  box.maxLength = maxLength;
  box.placeholder = placeholder;
  box.value = value;

  const counter = element("span", "counter muted", `${value.length}/${maxLength}`);
  box.addEventListener("input", () => {
    counter.textContent = `${box.value.length}/${maxLength}`;
  });

  wrap.append(box, counter);
  return { wrap, box };
}

export function textButton(label, className, onClick) {
  const button = element("button", className, label);
  button.type = "button";
  button.addEventListener("click", onClick);
  return button;
}
