import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { hashFile, snapshot, study } from "./study-config.mjs";

const read = (file) => readFileSync(file, "utf8");
const json = (file) => JSON.parse(read(file));
const loadCsv = (file) => {
  const [header, ...lines] = read(file).trimEnd().split(/\r?\n/u);
  const columns = header.split(",");
  return lines.map((line, index) => {
    const cells = [...line.matchAll(/(?:^|,)("(?:[^"]|"")*"|[^,]*)/gu)].map(([, value]) =>
      value.startsWith('"') ? value.slice(1, -1).replaceAll('""', '"') : value);
    if (cells.length !== columns.length) throw new Error(file + " has a cell count mismatch on data row " + (index + 1));
    return Object.fromEntries(columns.map((column, position) => [column, cells[position]]));
  });
};
const mean = xs => xs.reduce((sum, value) => sum + value, 0) / xs.length;
const percentile = (sorted, p) => sorted[Math.ceil(sorted.length * p) - 1];
const check = (condition, label) => { if (!condition) throw new Error(label); };
const eqNum = (actual, expected, label) =>
  check(expected === null ? actual === "" : actual !== "" && Math.abs(Number(actual) - expected) <= 0.000000501, label);

const [runId, extra] = process.argv.slice(2);
check(/^(pilot|final)-[a-z0-9-]+$/.test(runId ?? "") && !extra, "Usage: node inspect-run.mjs <run-id>.");
const run = join(study, "runs", runId);
const manifest = json(join(run, "study-run.json"));
const cli = json(join(run, "run.json"));
const { queryCount, minimumRelevantGrade, topK, trials } = cli.parameters;
check(manifest.status === "complete" && cli.status === "complete" && !cli.parameters.hybrid, "A completed two-engine run is required.");
for (const [file, sha] of Object.entries(manifest.artifactHashes))
  check(sha === await hashFile(join(run, file)), "Artifact changed: " + file);
const queriesFile = join(study, "fixtures", cli.parameters.queriesFile);
check(await hashFile(queriesFile) === cli.parameters.queriesSha256, "Query judgments do not match this run.");
const queries = new Map(json(queriesFile).map(query => [query.id, query]));
const catalog = new Map(json(snapshot).products.map(product => [product.sku, product]));
check(queries.size === queryCount && catalog.size === 1000, "Wrong query or corpus size.");

const rowKey = r => [r.queryId, r.trial, r.engine].join("|");
const raw = read(join(run, "rankings.jsonl")).trimEnd().split(/\r?\n/u).map(JSON.parse);
const rawCsv = loadCsv(join(run, "results.csv")).filter(row => row.rowType === "query");
const byKey = new Map(rawCsv.map(row => [rowKey(row), row]));
const validIds = new Set();
const metrics = ["mrr", "recallAt1", "recallAt5", "recallAt10", "ndcgAt10"];
const groups = new Map();
function rankingMetrics(hits, judgments) {
  const relevant = new Set([...judgments].filter(([, grade]) => grade >= minimumRelevantGrade).map(([sku]) => sku));
  if (!relevant.size) return null;
  const first = hits.findIndex(hit => relevant.has(hit.sku));
  const recall = cutoff => hits.slice(0, cutoff).filter(hit => relevant.has(hit.sku)).length / relevant.size;
  const dcg = grades => grades.slice(0, 10).reduce((sum, grade, index) => sum + (2 ** grade - 1) / Math.log2(index + 2), 0);
  return {
    mrr: first < 0 ? 0 : 1 / (first + 1),
    recallAt1: recall(1), recallAt5: recall(5), recallAt10: recall(10),
    ndcgAt10: dcg(hits.map(hit => judgments.get(hit.sku) ?? 0)) / dcg([...judgments.values()].sort((a, b) => b - a))
  };
}
check(raw.length === manifest.expectedMeasurements && rawCsv.length === raw.length && byKey.size === raw.length,
  "Raw result count or CSV keys are inconsistent.");
for (const row of raw) {
  const key = rowKey(row);
  const csv = byKey.get(key);
  const query = queries.get(row.queryId);
  check(csv && query && !validIds.has(key) && row.trial >= 1 && row.trial <= trials &&
    ["bm25", "semantic"].includes(row.engine) && [1, 2].includes(row.position), "Invalid measurement " + key);
  validIds.add(key);
  const judges = new Map(query.relevantProducts.map(r => [r.sku, r.relevanceGrade]));
  check(row.hits.length <= topK && new Set(row.hits.map(hit => hit.sku)).size === row.hits.length, "Invalid result length in " + key);
  row.hits.forEach((hit, i) => {
    check(catalog.has(hit.sku) && hit.rank === i + 1 && hit.grade === (judges.get(hit.sku) ?? 0) &&
      Number.isFinite(hit.score) && (i === 0 || hit.score <= row.hits[i-1].score + 0.000000001), "Invalid ranked hit in " + key);
  });
  const scores = rankingMetrics(row.hits, judges);
  check(csv.query === query.query && csv.queryGroup === query.queryGroup && csv.productType === query.productType &&
    Number(csv.position) === row.position && Number(csv.hitCount) === row.hits.length &&
    csv.hasRelevant === String(scores !== null) && Number.isFinite(row.latencyMs) && row.latencyMs >= 0, "CSV row mismatch for " + key);
  eqNum(csv.latencyMs, row.latencyMs, "Latency mismatch for " + key);
  for (const metric of metrics) eqNum(csv[metric], scores?.[metric] ?? null, metric + " mismatch for " + key);
  const summaryGroup = { all: "all", query_group: query.queryGroup, product_type: query.productType };
  for (const [type, group] of Object.entries(summaryGroup)) {
    const bucket = [row.engine, type, group].join("|");
    if (!groups.has(bucket)) groups.set(bucket, []);
    groups.get(bucket).push({ row, scores });
  }
}
for (const query of queries.values()) {
  for (let trial = 1; trial <= trials; trial++) {
    const bm25 = byKey.get(rowKey({ queryId: query.id, trial, engine: "bm25" }));
    const semantic = byKey.get(rowKey({ queryId: query.id, trial, engine: "semantic" }));
    check(bm25 && semantic && bm25.position !== semantic.position, "Missing or unordered engine pair.");
    if (trial > 1) {
      const previous = byKey.get(rowKey({ queryId: query.id, trial: trial - 1, engine: "bm25" }));
      check(bm25.position !== previous.position, "Engine order did not alternate on " + query.id);
    }
  }
}

const aggregates = loadCsv(join(run, "summary.csv"));
check(aggregates.length === groups.size, "Summary groups are incomplete.");
for (const s of aggregates) {
  const label = [s.engine, s.grouping, s.group].join("|");
  const group = groups.get(label);
  check(group && group.length === Number(s.observationCount), "Missing group observations: " + label);
  const judged = group.filter(item => item.scores !== null);
  const unmatched = group.filter(item => item.scores === null);
  check(Number(s.queryCount) === new Set(group.map(item => item.row.queryId)).size &&
    Number(s.answerableQueryCount) === new Set(judged.map(item => item.row.queryId)).size, "Summary counts differ: " + label);
  for (const metric of metrics)
    eqNum(s[metric], judged.length ? mean(judged.map(item => item.scores[metric])) : null, metric + " mismatch in " + label);
  const latencies = group.map(item => item.row.latencyMs).sort((a, b) => a - b);
  eqNum(s.meanMs, mean(latencies), "Mean latency mismatch in " + label);
  eqNum(s.p50Ms, percentile(latencies, .5), "p50 latency mismatch in " + label);
  eqNum(s.p95Ms, percentile(latencies, .95), "p95 latency mismatch in " + label);
  eqNum(s.noAnswerEmptyRate, unmatched.length ? mean(unmatched.map(item => item.row.hits.length === 0 ? 1 : 0)) : null,
    "Empty response rate mismatch in " + label);
}

const rankingSeries = new Map();
for (const row of raw) {
  const key = row.engine + "|" + row.queryId;
  if (!rankingSeries.has(key)) rankingSeries.set(key, new Set());
  rankingSeries.get(key).add(row.hits.map(hit => hit.sku).join("|"));
}
const unstableRankings = [...rankingSeries].filter(([, rankings]) => rankings.size > 1)
  .map(([key, rankings]) => ({ engine: key.split("|")[0], queryId: key.split("|")[1], distinctRankings: rankings.size }));

const audit = { status: "verified", measuredRows: raw.length, queries: queries.size, trials, groups: groups.size, unstableRankings };
writeFileSync(join(run, "audit.json"), JSON.stringify(audit, null, 2) + "\n");
console.log(runId, audit);
