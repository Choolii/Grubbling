// What a tool does, in the words the chat shows. Pure, so the tests read the same words.
const WORDS = {
  get_timeline: "Reading the timeline",
  get_instructions: "Reading your instructions",
  get_day_plan: "Reading the day plan",
  get_states: "Checking devices",
  get_history: "Reading device history",
  get_memory: "Reading the home's memory",
  find_entities: "Finding devices",
  get_prices: "Checking prices",
  get_price_curve: "Checking the price curve",
  get_reviews: "Reading the daily reviews",
  get_weather_forecast: "Checking the weather",
  get_heat_model: "Reading the heat model",
  get_storage: "Checking storage",
  get_agents: "Looking up the other agents",
  ask_agent: "Asking another agent",
  search_tools: "Looking for the right tool",
  get_attention: "Checking what needs attention",
  get_checks: "Reading the goal checks",
  get_days_ahead: "Reading the outlook",
  get_economy: "Reading costs and savings",
  get_goal_plans: "Reading the goal plans",
  get_home: "Reading the home",
  get_home_description: "Reading about the home",
  get_instruction: "Reading an instruction",
  get_instruction_automation: "Reading a rule's automation",
  get_instruction_lessons: "Reading what was learned",
  get_latest_review: "Reading the newest review",
  get_log: "Reading the log",
  get_overrides: "Checking manual overrides",
  get_plan: "Reading the planned actions",
  get_rule_runs: "Reading rule runs",
  get_status: "Checking the setup",
  get_storage_summary: "Checking storage",
  list_agents: "Looking up the other agents",
  list_handbooks: "Reading the handbooks",
  list_instructions: "Reading your instructions",
  suggest_memory: "Suggesting a note",
  suggest_handbook: "Suggesting a handbook line",
  suggest_instruction: "Suggesting an instruction",
  remember: "Updating its notes",
  create_instruction: "Asking to create an instruction",
  answer_instruction: "Asking to answer an instruction's question",
  redraft_instruction: "Asking to rewrite an instruction",
  activate_instruction: "Asking to switch on an instruction",
  pause_instruction: "Asking to pause an instruction",
  clear_override: "Asking to end a manual override",
  remake_day_plan: "Asking to make the day plan again",
  run_agent: "Asking to run an agent",
  add_home_note: "Asking to add a note",
  ask_user: "Asking you"
};

// The line that opens the steps of a reply: "Worked for 12 s · 4 steps, 1 did not work". An older reply has no time.
export function stepsTitle(steps, seconds = null) {
  const count = steps.length === 1 ? "1 step" : `${steps.length} steps`;
  const failed = steps.filter(step => step.failed).length;
  const words = failed === 0 ? count : `${count}, ${failed} did not work`;
  return seconds === null ? words : `Worked for ${durationWords(seconds)} · ${words}`;
}

function durationWords(seconds) {
  return seconds < 60 ? `${Math.max(seconds, 1)} s` : `${Math.floor(seconds / 60)} min ${seconds % 60} s`;
}

// A tool without words of its own shows its name, such as "Call service".
export function stepWords(tool) {
  const plain = tool.replace(/_/g, " ");
  return WORDS[tool] ?? plain.charAt(0).toUpperCase() + plain.slice(1);
}
