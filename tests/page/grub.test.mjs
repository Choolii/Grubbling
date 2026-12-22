import assert from "node:assert/strict";
import { test } from "node:test";
import { eyesFor, kindOf } from "../../src/Grubbling/wwwroot/js/grub.js";

test("a built-in job has its own kind, whatever its name", () => {
  assert.equal(kindOf({ job: "Plan", name: "Day plan" }), "planner");
  assert.equal(kindOf({ job: "Review", name: "Daily review" }), "review");
  assert.equal(kindOf({ job: "Draft" }), "brand");
});

test("a ready-made agent is known by its name", () => {
  assert.equal(kindOf({ name: "Heat model" }), "heat");
  assert.equal(kindOf({ name: "Storage keeper" }), "storage");
  assert.equal(kindOf({ name: "Troubleshooter" }), "trouble");
  assert.equal(kindOf({ name: "Home layout" }), "layout");
});

test("any other agent gets a generic kind that stays the same", () => {
  const generic = ["cloud", "cat", "sprout", "ghost", "cabin"];
  for (const name of ["Kitchen manager", "Pool", "Nattvakt", ""]) {
    assert.ok(generic.includes(kindOf({ name })));
    assert.equal(kindOf({ name }), kindOf({ name }));
  }
});

test("the mood moves the pupils, and sleep closes the eyes", () => {
  assert.deepEqual(eyesFor("ask"), { asleep: false, leftX: 23.5, rightX: 40.5, y: 37 });
  assert.equal(eyesFor("think").leftX, 25.5);
  assert.ok(eyesFor("think").y < 37);
  assert.ok(eyesFor("sleep").asleep);
});
