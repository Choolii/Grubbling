import { chip, element, problemFrom, row } from "./dom.js";
import { modelForm } from "./model-form.js";
import { deleteModel, testModel } from "./providers.js";
import { resultLine, runChange, setBusy, textButton } from "./row-actions.js";

// The speed names the panel shows, in place of OpenAI's names.
const SPEED_LABELS = { priority: "faster", flex: "cheaper" };

// One model under its provider: its name, chips for the settings that are set, and Test, Edit and Delete.
// The result of Test shows under the row. A failed test is an answer too, and its reason is shown in red.
export function modelRow(providerId, model, page) {
  const wrapper = element("div", "model");
  const context = { providerId, model, page, buttons: [], result: resultLine() };

  const actions = element("div", "provider-actions");
  context.testButton = textButton(context, "Test", "button", runTest);
  actions.append(
    context.testButton,
    textButton(context, "Edit", "button", edit),
    textButton(context, "Delete", "button button-danger", deleteWithConfirm)
  );

  const line = row(model.model, null, actions);
  line.querySelector(".row-main").append(chipsFor(model));
  wrapper.append(line, context.result);
  return wrapper;
}

// Only the settings that are set get a chip, so a plain model has none.
function chipsFor(model) {
  const chips = element("div", "model-chips");
  if (model.reasoningEffort) {
    chips.append(chip(model.reasoningEffort, "primary"));
  }

  if (model.speed) {
    chips.append(chip(SPEED_LABELS[model.speed] ?? model.speed, "neutral"));
  }

  if (model.temperature !== null) {
    chips.append(chip(`temperature ${model.temperature}`, "neutral"));
  }

  // Both prices are needed for the Economy tab to know the cost, so the chip shows only when both are set.
  if (model.priceIn !== null && model.priceOut !== null) {
    chips.append(chip(`${model.priceIn} in, ${model.priceOut} out`, "neutral"));
  }

  return chips;
}

async function runTest(context) {
  context.result.hidden = true;
  setBusy(context, true);
  context.testButton.textContent = "Testing…";

  try {
    const reply = await testModel(context.model.id);
    showTestResult(context.result, reply);
  } catch (error) {
    context.result.replaceChildren(problemFrom(error));
    context.result.hidden = false;
  } finally {
    context.testButton.textContent = "Test";
    setBusy(context, false);
  }
}

function showTestResult(result, reply) {
  result.hidden = false;
  if (reply.ok) {
    result.className = "provider-result test-ok";
    result.textContent = `Answered in ${reply.seconds.toFixed(1)} s`;
    return;
  }

  result.className = "provider-result test-error";
  result.textContent = reply.error;
}

function edit(context) {
  const { providerId, model, page } = context;
  page.showForm(modelForm(providerId, model, { saved: page.changed, cancel: page.hideForm }));
}

function deleteWithConfirm(context) {
  if (!window.confirm("Delete this model?")) {
    return undefined;
  }

  return runChange(context, () => deleteModel(context.model.id));
}
