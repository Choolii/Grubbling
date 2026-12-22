// "What it has learned": the lessons the daily reviews wrote about one adjustment. Each row can be forgotten, for a lesson
// that is wrong. The text is built with textContent only, like the rest of the page.
import { getJson, remove } from "./api.js";
import { element, problemFrom, row } from "./dom.js";

// The lesson's day is a calendar day, not a moment, so it is shown in UTC. Then it reads the same day in every browser zone.
const LEARNED_ON = new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "short", timeZone: "UTC" });

const EMPTY_TEXT = "Nothing yet. After each daily review the AI writes down what the day showed about this house.";
const FOOTNOTE = "The day plan reads these. Forget one that is wrong.";

// The section under an adjustment's page. The lessons are read after the page is shown, so the page does not wait for them.
export function lessonsSection(instructionId) {
  const view = { instructionId, feedback: element("div"), list: element("div") };
  const section = element("div", "page-section");
  section.append(element("p", "section-label", "What it has learned"), view.feedback, view.list);
  loadLessons(view);
  return section;
}

async function loadLessons(view) {
  try {
    const lessons = await getJson(lessonsPath(view.instructionId));
    view.list.replaceChildren(...lessonNodes(view, lessons));
  } catch (error) {
    view.list.replaceChildren(problemFrom(error));
  }
}

function lessonNodes(view, lessons) {
  if (lessons.length === 0) {
    return [element("p", "muted", EMPTY_TEXT)];
  }

  const nodes = lessons.map(lesson => lessonRow(view, lesson));
  nodes.push(element("p", "muted", FOOTNOTE));
  return nodes;
}

function lessonRow(view, lesson) {
  const forget = element("button", "lesson-forget", "Forget");
  forget.type = "button";
  forget.addEventListener("click", () => forgetLesson(view, lesson, forget));

  const learned = `learned ${LEARNED_ON.format(new Date(`${lesson.learnedOn}T00:00:00Z`))}`;
  return row(lesson.text, learned, forget);
}

// The button is off while the request runs, so a double click removes the lesson once. A failure stays in the section.
async function forgetLesson(view, lesson, button) {
  button.disabled = true;
  view.feedback.replaceChildren();
  try {
    await remove(`${lessonsPath(view.instructionId)}/${encodeURIComponent(lesson.id)}`);
  } catch (error) {
    view.feedback.replaceChildren(problemFrom(error));
    button.disabled = false;
    return;
  }

  await loadLessons(view);
}

function lessonsPath(instructionId) {
  return `api/instructions/${encodeURIComponent(instructionId)}/lessons`;
}
