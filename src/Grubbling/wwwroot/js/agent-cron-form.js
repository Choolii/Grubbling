// The "Advanced: cron" part of the agent form. A cron expression is for the times the rows cannot say, such as every 15
// minutes. The page shows the next runs as the expression is typed, and the AI can write the expression from plain words.
import { element, problemFrom } from "./dom.js";
import { labelled, textInput } from "./form-fields.js";
import { askCron, loadCronPreview } from "./agent-api.js";

// The preview waits this long after the last key, so a half-typed expression is not sent for each letter.
const DEBOUNCE_MS = 400;

// The lines the preview shows, as text: the next runs in words, the count a day, or the problem. The cap sentence is set
// when the count is over the agent's limit. Pure, so the page and a check in node read the same sentences.
export function previewText(preview, limit) {
  if (!preview.ok) {
    return { problem: preview.problem, times: [], perDay: "", cap: null };
  }

  return {
    problem: null,
    times: preview.nextRuns.map(run => run.words),
    perDay: runsADay(preview.perDay),
    cap: capSentence(preview.perDay, limit)
  };
}

// "1 run a day", or "96 runs a day".
export function runsADay(count) {
  return `${count} ${count === 1 ? "run" : "runs"} a day`;
}

// The same sentence the server gives when a save is refused. Null when there is no limit typed, or the count is within it.
export function capSentence(count, limit) {
  if (limit === null || count <= limit) {
    return null;
  }

  return `This runs ${count} times a day, more than the agent's limit of ${limit}. Raise the limit or pick a sparser schedule.`;
}

// The expression field, the words box and the answer. read() gives the expression as it is typed, or null when it is empty.
// limitOf() gives the runs-per-day limit from the form, or null when none is typed.
export function cronEditor(initial, limitOf) {
  const input = textInput("text", initial ?? "", "*/15 6-21 * * 1-5");
  const preview = element("div", "cron-preview");
  const words = textInput("text", "", "every 15 minutes from 6 to 22 on weekdays");
  const askButton = element("button", "button", "Ask AI");
  askButton.type = "button";
  const answer = element("div", "cron-answer");
  const clearButton = element("button", "button-link", "Clear");
  clearButton.type = "button";

  let timer = null;

  // The folded section starts open when the agent already has a cron, so the user sees what runs.
  const node = element("details", "cron-advanced");
  node.open = Boolean(initial);
  node.append(
    element("summary", null, "Advanced: cron"),
    element("p", "form-help", "For times the rows cannot say, such as every 15 minutes. Five fields: minute, hour, day of month, month, day of week."),
    labelled("Cron expression", input),
    preview,
    describeRow(words, askButton),
    answer,
    clearButton
  );

  input.addEventListener("input", () => {
    clearTimeout(timer);
    timer = setTimeout(() => showPreview(input.value.trim()), DEBOUNCE_MS);
  });

  askButton.addEventListener("click", () => askFor(words.value.trim()));

  clearButton.addEventListener("click", () => {
    clearTimeout(timer);
    input.value = "";
    preview.replaceChildren();
  });

  async function showPreview(expression) {
    if (expression === "") {
      preview.replaceChildren();
      return;
    }

    let result;
    try {
      result = await loadCronPreview(expression);
    } catch (error) {
      preview.replaceChildren(problemFrom(error));
      return;
    }

    // Typing goes on while the answer comes. Only the answer for what is in the field now is shown.
    if (input.value.trim() === expression) {
      preview.replaceChildren(...previewNodes(previewText(result, limitOf())));
    }
  }

  async function askFor(text) {
    if (text === "") {
      answer.replaceChildren(element("p", "notice notice-error", "Write when it should run first."));
      return;
    }

    answer.replaceChildren(element("p", "muted", "Asking…"));
    askButton.disabled = true;
    try {
      const result = await askCron(text);
      answer.replaceChildren(...answerNodes(result, useAnswer));
    } catch (error) {
      answer.replaceChildren(problemFrom(error));
    } finally {
      askButton.disabled = false;
    }
  }

  // "Use this" puts the AI's expression in the field, and shows its runs without waiting for the debounce.
  function useAnswer(cron) {
    input.value = cron;
    answer.replaceChildren();
    showPreview(cron);
  }

  if (initial) {
    showPreview(initial);
  }

  return {
    node,
    read: () => (input.value.trim() === "" ? null : input.value.trim())
  };
}

function describeRow(words, askButton) {
  const row = element("div", "cron-describe");
  row.append(labelled("Describe it in words", words), askButton);
  return row;
}

// The preview's nodes: the problem in warning style, or the next runs, the count a day, and the cap when it is over the limit.
function previewNodes(text) {
  if (text.problem) {
    return [element("p", "notice notice-warning", text.problem)];
  }

  const nodes = [timesList(text.times), element("p", "muted", text.perDay)];
  if (text.cap) {
    nodes.push(element("p", "notice notice-warning", text.cap));
  }

  return nodes;
}

// The AI's answer: the expression, what it means, the next runs and a button that fills the field. Its reason is shown
// under that, when it has one, so the user knows why the expression is missing or not right.
export function answerNodes(result, onUse) {
  const nodes = [];
  if (result.cron) {
    nodes.push(element("p", "cron-answer-expression", result.cron));
  }

  if (result.explanation) {
    nodes.push(element("p", "muted", result.explanation));
  }

  if (result.preview?.ok) {
    nodes.push(timesList(result.preview.nextRuns.map(run => run.words)));
  }

  // An expression that cannot run, such as one that does not parse, is not offered.
  if (result.cron && result.preview?.ok) {
    const use = element("button", "button", "Use this");
    use.type = "button";
    use.addEventListener("click", () => onUse(result.cron));
    nodes.push(use);
  }

  if (result.problem) {
    nodes.push(element("p", "notice notice-warning", result.problem));
  }

  return nodes;
}

function timesList(words) {
  const list = element("ul", "cron-times");
  list.append(...words.map(word => element("li", "muted", word)));
  return list;
}
