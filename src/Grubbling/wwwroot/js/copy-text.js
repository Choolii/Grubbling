// Puts a text on the clipboard.
import { element } from "./dom.js";

// The clipboard API is only there on secure pages. A plain page on the local network uses the older copy command.
export async function copyText(text) {
  if (navigator.clipboard?.writeText) {
    await navigator.clipboard.writeText(text);
    return;
  }

  const field = element("textarea", "copy-field");
  field.value = text;
  document.body.append(field);
  field.select();
  const copied = document.execCommand("copy");
  field.remove();

  if (!copied) {
    throw new Error("The browser did not allow copying.");
  }
}
