// The grubblings: the small characters that stand for Grubbling and its agents. Each kind has its own shape and colour,
// and the mood moves the eyes. Built node by node, so no markup is ever parsed.

const SVG = "http://www.w3.org/2000/svg";
const DOME = "M10 34C10 16 18 7 32 7s22 9 22 27v20a4 4 0 0 1-4 4H14a4 4 0 0 1-4-4z";

// Every shape leaves room for the eyes, which always sit at the same place in the 64 by 64 box.
const KINDS = {
  brand: ["#2f8f77", DOME],
  planner: ["#3d8be6", DOME],
  heat: ["#f47230", "M33 3c3 9 22 17 22 35 0 13-10 20-23 20S9 51 9 38c0-9 5-13 9-20 2 4 4 6 6 6 4-4 7-12 9-21z"],
  storage: ["#f2a600", "M7 20a6 6 0 0 1 6-6h38a6 6 0 0 1 6 6v32a6 6 0 0 1-6 6H13a6 6 0 0 1-6-6z"],
  trouble: ["#8a73ea", "M27 7.500a10 10 0 0 1 10 0l14 8a10 10 0 0 1 5 8.700v15.600a10 10 0 0 1-5 8.700l-14 8a10 10 0 0 1-10 0l-14-8a10 10 0 0 1-5-8.700V24.200a10 10 0 0 1 5-8.700z"],
  review: ["#00b894", "M5 54C5 32 16 18 32 18s27 14 27 36a4 4 0 0 1-4 4H9a4 4 0 0 1-4-4z"],
  cabin: ["#ee7fac", "M27.500 8a7 7 0 0 1 9 0L54 23.500a6 6 0 0 1 2 4.500v26a4 4 0 0 1-4 4H12a4 4 0 0 1-4-4V28a6 6 0 0 1 2-4.500z"],
  // A floor plan: two blocks, one higher than the other.
  layout: ["#a9805a", "M8 12a6 6 0 0 1 6-6h14a6 6 0 0 1 6 6v6h16a6 6 0 0 1 6 6v28a6 6 0 0 1-6 6H14a6 6 0 0 1-6-6z"],
  // The four below are for the agents the user makes.
  cloud: ["#6372e0", "M16 56C8 56 4 50 4 44c0-6 4-10 9-11-1-10 6-17 13-16 3-7 16-8 21-1 8-2 15 5 13 14 6 1 9 7 9 13 0 8-5 13-13 13z"],
  cat: ["#d8584f", "M9 6l15 12h16L55 6l4 30c1 14-10 22-27 22S4 50 5 36z"],
  sprout: ["#72ad33", "M32 17c-1-10 6-15 16-13-1 8-6 13-13 14 14 2 23 12 23 23 0 13-11 19-26 19S6 54 6 41c0-13 11-23 26-24z"],
  ghost: ["#26a5c4", "M9 29C9 15 19 6 32 6s23 9 23 23v29l-8-6-7 6-8-6-8 6-7-6-8 6z"]
};

const BUILT_IN_JOBS = { Plan: "planner", Review: "review", Draft: "brand", Inventory: "layout", Learn: "cabin" };

// The ready-made agents, and Grubbling itself in the chats.
const NAMES = {
  "heat model": "heat",
  "storage keeper": "storage",
  "troubleshooter": "trouble",
  "home layout": "layout",
  "grubbling": "brand"
};

const GENERIC = ["cloud", "cat", "sprout", "ghost", "cabin"];

// Where the pupils look: [sideways, up or down] from the middle of each eye.
const LOOKS = { awake: [0, 1.5], think: [2, -2.8], ask: [0, 0] };

// The kind for an agent: a built-in job, else a known name, else a pick that stays the same for the same name.
export function kindOf({ job, name = "" }) {
  if (job && Object.hasOwn(BUILT_IN_JOBS, job)) {
    return BUILT_IN_JOBS[job];
  }

  const key = name.trim().toLowerCase();
  if (Object.hasOwn(NAMES, key)) {
    return NAMES[key];
  }

  return GENERIC[hashOf(key) % GENERIC.length];
}

// Where the pupils are for a mood. A sleeping grubbling has closed eyes instead.
export function eyesFor(mood) {
  const [x, y] = LOOKS[mood] ?? LOOKS.awake;
  return { asleep: mood === "sleep", leftX: 23.5 + x, rightX: 40.5 + x, y: 37 + y };
}

// The drawing is only for looks, so a screen reader skips it. The text beside it says who it is.
export function grubNode(kind, mood = "awake", size = 40) {
  const [fill, outline] = KINDS[kind] ?? KINDS.brand;
  const node = shape("svg", { class: "grub", viewBox: "0 0 64 64", width: size, height: size, "aria-hidden": "true" });
  node.append(shape("path", { d: outline, fill }), ...eyeNodes(eyesFor(mood)));
  return node;
}

function eyeNodes(eyes) {
  if (eyes.asleep) {
    const d = "M18 37q5.5 4.5 11 0M35 37q5.5 4.5 11 0";
    return [shape("path", { d, fill: "none", stroke: "#15211d", "stroke-width": 2.6, "stroke-linecap": "round" })];
  }

  return [
    shape("circle", { cx: 23.5, cy: 37, r: 6.5, fill: "#ffffff" }),
    shape("circle", { cx: 40.5, cy: 37, r: 6.5, fill: "#ffffff" }),
    shape("circle", { cx: eyes.leftX, cy: eyes.y, r: 3.2, fill: "#15211d" }),
    shape("circle", { cx: eyes.rightX, cy: eyes.y, r: 3.2, fill: "#15211d" })
  ];
}

function shape(tag, attributes) {
  const node = document.createElementNS(SVG, tag);
  for (const [name, value] of Object.entries(attributes)) {
    node.setAttribute(name, value);
  }

  return node;
}

function hashOf(text) {
  let hash = 0;
  for (const character of text) {
    hash = (hash * 31 + character.codePointAt(0)) % 100003;
  }

  return hash;
}
