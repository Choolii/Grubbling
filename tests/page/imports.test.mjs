import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { test } from "node:test";

// The page has no build step, so a renamed function or file would first fail in the browser, with an empty page.
// This checks that everything a script imports exists.
const folder = new URL("../../src/Grubbling/wwwroot/js/", import.meta.url);
const files = readdirSync(folder).filter(name => name.endsWith(".js"));
const sources = new Map(files.map(name => [name, readFileSync(new URL(name, folder), "utf8")]));

for (const [name, source] of sources) {
  test(`${name} imports only what exists`, () => {
    for (const [, names, target] of source.matchAll(/^import\s*\{([^}]*)\}\s*from\s*"\.\/([^"]+)"/gm)) {
      assert.ok(sources.has(target), `${target} does not exist`);
      const exported = exportsOf(sources.get(target));
      for (const imported of namesIn(names)) {
        assert.ok(exported.has(imported), `${target} does not export ${imported}`);
      }
    }
  });
}

test("index.html loads scripts that exist", () => {
  const html = readFileSync(new URL("../index.html", folder), "utf8");
  const scripts = [...html.matchAll(/<script[^>]*src="js\/([^"]+)"/g)].map(match => match[1]);
  assert.ok(scripts.length > 0);
  for (const script of scripts) {
    assert.ok(sources.has(script), `${script} does not exist`);
  }
});

function exportsOf(source) {
  const names = new Set();
  for (const [, name] of source.matchAll(/^export\s+(?:async\s+)?(?:function\*?|const|let|class)\s+([A-Za-z0-9_$]+)/gm)) {
    names.add(name);
  }

  for (const [, list] of source.matchAll(/^export\s*\{([^}]*)\}/gm)) {
    list.split(",").map(part => part.trim().split(/\s+as\s+/).pop()).filter(Boolean).forEach(name => names.add(name));
  }

  return names;
}

// "a, b as c" imports a and b.
function namesIn(list) {
  return list.split(",").map(part => part.trim().split(/\s+as\s+/)[0]).filter(Boolean);
}
