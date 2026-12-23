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
  ask_user: "Asking you"
};

// A tool without words of its own shows its name, such as "Call service".
export function stepWords(tool) {
  const plain = tool.replace(/_/g, " ");
  return WORDS[tool] ?? plain.charAt(0).toUpperCase() + plain.slice(1);
}
