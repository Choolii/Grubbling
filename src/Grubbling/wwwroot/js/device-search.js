// The search box over a long list of devices. It hides the rows that do not match, and nothing is read again.
import { element } from "./dom.js";

// A short list is quicker to read than to search.
const SEARCH_FROM = 8;

// Kept while the page is open, so a saved device does not clear the search.
let query = "";

// The nodes to put above the list: none for a short one, else the box and the line that says when nothing matches.
export function deviceSearch(list) {
  if (list.querySelectorAll(".device").length < SEARCH_FROM) {
    return [];
  }

  const input = element("input", "field device-search");
  input.type = "search";
  input.placeholder = "Search by name, entity id or room";
  input.setAttribute("aria-label", "Search devices");
  input.value = query;

  const none = element("p", "muted", "No device matches.");
  const show = () => {
    none.hidden = showMatches(list, query);
  };
  input.addEventListener("input", () => {
    query = input.value;
    show();
  });

  show();
  return [input, none];
}

// Shows the rows that hold the text, and only the room headings that still have one. True when any row is shown.
function showMatches(list, text) {
  const wanted = text.trim().toLowerCase();
  let heading = null;
  let any = false;
  for (const node of list.children) {
    if (node.classList.contains("device-room")) {
      heading = node;
      heading.hidden = true;
    } else if (node.classList.contains("device")) {
      node.hidden = !node.querySelector(".row").textContent.toLowerCase().includes(wanted);
      any ||= !node.hidden;
      if (heading && !node.hidden) {
        heading.hidden = false;
      }
    }
  }

  return any;
}
