// The top of Home: today's headline from the day plan, and the box where a wish is written. The box only hands its text to
// the Instructions tab, so nothing runs from here.
import { offerSuggestion } from "./draft-handoff.js";
import { element } from "./dom.js";
import { isLong, splitOutlook } from "./headline.js";
import { swap } from "./keep-focus.js";
import { dayKey } from "./time.js";

// Wired once, when the app starts on Home. The form is plain HTML, so a refresh never touches what is typed.
let wired = false;

export function wireWishForm() {
  if (wired) {
    return;
  }

  wired = true;
  const form = document.getElementById("wish-form");
  form.addEventListener("submit", event => {
    event.preventDefault();
    const field = document.getElementById("wish-text");
    const text = field.value.trim();
    if (text !== "") {
      field.value = "";
      offerSuggestion({ text });
    }
  });
}

// The outlook is only an opinion, and only current, when the AI made it today.
export function drawHeadline(dayPlan, hasItems, nowMs) {
  const current = dayPlan && dayPlan.fromAi && dayPlan.day === dayKey(new Date(nowMs));
  const { headline, rest } = current ? splitOutlook(dayPlan.outlook) : { headline: "", rest: "" };
  const title = headline || (hasItems ? "The plan for today" : "Nothing planned yet");

  const heading = element("h1", "hero-title", title);
  heading.classList.toggle("is-long", isLong(title));

  const nodes = [heading];
  if (headline) {
    const planned = `Planned by Day plan · ${dayPlan.trigger}.`;
    nodes.push(element("p", "hero-sub", rest ? `${rest} ${planned}` : planned));
  }

  swap(document.getElementById("hero-words"), nodes);
}
