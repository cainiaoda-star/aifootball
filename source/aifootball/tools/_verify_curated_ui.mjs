import { readFileSync } from "node:fs";
import { createContext, runInContext } from "node:vm";

const indexPath = new URL("../src/AiFootBall.Api/wwwroot/index.html", import.meta.url);
const html = readFileSync(indexPath, "utf8");

function extractFunction(name) {
  const start = html.indexOf(`function ${name}(`);
  if (start < 0) throw new Error(`missing function ${name}`);
  let depth = 0;
  let began = false;
  for (let i = start; i < html.length; i++) {
    const ch = html[i];
    if (ch === "{") { depth++; began = true; }
    else if (ch === "}") {
      depth--;
      if (began && depth === 0) return html.slice(start, i + 1);
    }
  }
  throw new Error(`unclosed function ${name}`);
}

const code = [
  `const BD_SIDE_TEXT = { "3": "主胜", "1": "平", "0": "客胜" };`,
  `const BD_SIDE_CLS = { "3": "hit-tag", "1": "draw-tag", "0": "miss-tag" };`,
  extractFunction("esc"),
  extractFunction("curatedMaxPicksLabel"),
  extractFunction("renderBdSpfGroup"),
].join("\n");

const ctx = createContext({});
runInContext(code, ctx);
const { curatedMaxPicksLabel, renderBdSpfGroup } = ctx;

const results = [];
function check(name, ok, detail = "") {
  results.push({ name, ok, detail });
  console.log(ok ? "PASS" : "FAIL", name, detail ? "- " + detail : "");
}

for (const [maxPicks, unit, expect] of [
  [0, "场", "不限场数，满足条件即展示"],
  [null, "场", "不限场数，满足条件即展示"],
  [undefined, "注", "不限注数，满足条件即展示"],
  [4, "场", "最多 4 场"],
]) {
  const got = curatedMaxPicksLabel(maxPicks, unit);
  check(`curatedMaxPicksLabel(${maxPicks}, ${unit})`, got === expect, `got=${JSON.stringify(got)}`);
}

const legacyBug = 0 || 4;
check("legacy 0||4", legacyBug === 4, `value=${legacyBug}`);
check("fix uses unlimited label", curatedMaxPicksLabel(0, "场").includes("不限"));

const pick = (i) => ({
  matchNo: String(100 + i),
  leagueName: "英超",
  homeTeam: "H" + i,
  awayTeam: "A" + i,
  handicap: -1,
  handicapSide: "3",
  handicapSideName: "让胜",
  handicapProbability: 60 + i,
  handicapOdds: 2.1,
  reason: "test",
});
const groupHtml = renderBdSpfGroup("t", Array.from({ length: 6 }, (_, i) => pick(i)), "steady");
const trCount = (groupHtml.match(/<tr>/g) || []).length;
check("renderBdSpfGroup 6 rows data+header", trCount === 7, `tr=${trCount}`);

const meta0 = { maxPicks: 0, totalBefore: 8, shown: 6 };
const bdNote = curatedMaxPicksLabel(meta0.maxPicks, "场");
check("BD note maxPicks=0", bdNote.includes("不限场数"), bdNote);

if (results.some((r) => !r.ok)) process.exit(1);
console.log("ALL", results.length, "checks passed");
