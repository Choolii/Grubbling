import { element } from "./dom.js";

// The small builders the provider, model and jobs forms share, so each form reads the same way.

// A label with its control inside, so a click on the caption reaches the control. Help text sits under the control.
export function labelled(caption, control, help) {
  const label = element("label", "form-field");
  label.append(element("span", "form-label", caption), control);
  if (help) {
    label.append(element("span", "form-help", help));
  }

  return label;
}

export function textInput(type, value, placeholder) {
  const input = element("input", "field");
  input.type = type;
  input.value = value;
  if (placeholder) {
    input.placeholder = placeholder;
  }

  return input;
}

// options are { value, label }. The one whose value equals current is picked. An empty value means "the default".
export function selectInput(options, current) {
  const select = element("select", "field");
  for (const option of options) {
    select.append(new Option(option.label, option.value, false, option.value === current));
  }

  return select;
}

// An empty number is sent as null, so the server uses its default and no temperature is sent.
export function numberOrNull(text) {
  if (text.trim() === "") {
    return null;
  }

  return Number(text);
}
