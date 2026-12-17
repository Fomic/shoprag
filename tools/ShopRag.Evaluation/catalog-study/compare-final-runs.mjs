import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { hashFile, snapshot, study } from "./study-config.mjs";

const read = path => readFileSync(path, "utf8");
const json = path => JSON.parse(read(path));
const [primaryId, repeatId, extra] = process.argv.slice(2);
if (extra || primaryId === repeatId || ![primaryId, repeatId].every(id => /^final-[a-z0-9-]+$/.test(id ?? "")))
  throw new Error("Usage: node compare-final-runs.mjs <primary-final-run> <repeat-final-run>.");

async function load(id) {
  const directory = join(study, "runs", id);
  const audit = json(join(directory, "audit.json"));
  const manifest = json(join(directory, "study-run.json"));
  const cli = json(join(directory, "run.json"));
  if (audit.status !== "verified" || manifest.status !== "complete" || audit.measuredRows !== manifest.expectedMeasurements ||
      await hashFile(join(directory, "rankings.jsonl")) !== manifest.artifactHashes["rankings.jsonl"])
    throw new Error("Expected a verified complete run: " + id);
  const rows = read(join(directory, "rankings.jsonl")).trimEnd().split(/\r?\n/u).map(JSON.parse);
  return { manifest, params: cli.parameters, audit, rows };
}

const [primary, repeat] = await Promise.all([load(primaryId), load(repeatId)]);
for (const key of ["queryCount", "queriesSha256", "topK", "minimumRelevantGrade", "seed", "trials", "warmupSha256"])
  if (primary.params[key] !== repeat.params[key]) throw new Error("Run parameters differ at " + key);
for (const key of ["searchableTextSha256", "storedVectorTextDigestSha256"])
  if (primary.manifest.corpus[key] !== repeat.manifest.corpus[key]) throw new Error("Different corpus digest at " + key);

const key = row => [row.queryId, row.engine, row.trial].join("|");
const order = row => JSON.stringify(row.hits.map(hit => hit.sku));
const repeated = new Map(repeat.rows.map(row => [key(row), row]));
const differences = primary.rows.filter(row => !repeated.has(key(row)) || order(row) !== order(repeated.get(key(row)))).map(key);
const currentFixture = join(study, "fixtures", primary.params.queriesFile);
if (primary.params.queriesSha256 !== await hashFile(currentFixture)) throw new Error("The final fixture differs from the recorded hash.");
const queries = json(currentFixture);
const products = new Map(json(snapshot).products.map(product => [product.sku, product]));
const trialOne = new Map(primary.rows.filter(row => row.trial === 1).map(row => [key(row), row]));
const groups = {};
const reportRows = [];
for (const query of queries) {
  const group = groups[query.queryGroup] ??= { queries: 0, bm25Earlier: 0, semanticEarlier: 0, sameRank: 0 };
  group.queries++;
  const bm25 = trialOne.get(query.id + "|bm25|1");
  const semantic = trialOne.get(query.id + "|semantic|1");
  const first = row => row.hits.find(hit => hit.grade >= primary.params.minimumRelevantGrade);
  const lexicalHit = first(bm25);
  const denseHit = first(semantic);
  const gap = (lexicalHit?.rank ?? primary.params.topK + 1) - (denseHit?.rank ?? primary.params.topK + 1);
  const earlier = query.queryGroup === "unanswerable" ? "" : gap > 0 ? "semantic" : gap < 0 ? "bm25" : "tie";
  if (earlier) group[earlier === "tie" ? "sameRank" : earlier + "Earlier"]++;
  const lead = row => [row.hits[0]?.sku, products.get(row.hits[0]?.sku)?.name, row.hits[0]?.grade];
  reportRows.push([query.id, query.queryGroup, query.productType, query.query,
    lexicalHit?.rank, lexicalHit?.sku, ...lead(bm25), denseHit?.rank, denseHit?.sku, ...lead(semantic), earlier]);
}

const output = join(study, "comparison-" + primaryId + "-" + repeatId);
const csv = value => '"' + String(value ?? "").replaceAll('"', '""') + '"';
writeFileSync(output + ".csv", [
  "queryId,queryGroup,productType,query,bm25FirstRelevantRank,bm25FirstRelevantSku,bm25TopSku,bm25TopName,bm25TopGrade,semanticFirstRelevantRank,semanticFirstRelevantSku,semanticTopSku,semanticTopName,semanticTopGrade,earlierFirstRelevant",
  ...reportRows.map(row => row.map(csv).join(",")), ""
].join("\n"));
const report = {
  primary: primaryId, repeat: repeatId, pairedMeasurements: primary.rows.length,
  sameOrderedSkuLists: primary.rows.length - differences.length, differences,
  stableWithinBothRuns: primary.audit.unstableRankings.length === 0 && repeat.audit.unstableRankings.length === 0,
  firstRelevantByGroup: groups
};
writeFileSync(output + ".json", JSON.stringify(report, null, 2) + "\n");
console.log(report);
