import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { join } from "node:path";
import { pilot, final, warmup } from "./catalog-query-rules.mjs";

const root = fileURLToPath(new URL("../../../", import.meta.url));
const snapshotFile = join(root, "tools/ShopRag.SeedData/data/shoprag-real-1000-20261206.json");
const output = join(root, "docs/research/catalog-search-20261208/fixtures");
const { products } = JSON.parse(readFileSync(snapshotFile, "utf8"));
if (products.length !== 1000 || new Set(products.map(product => product.sku)).size !== 1000)
  throw new Error("The frozen snapshot must contain exactly 1000 distinct SKUs.");

const norm = value => value.normalize("NFC").trim().replace(/\s+/gu, " ").toLowerCase();
const textSeen = new Set(warmup.map(norm));
const exactSkuSeen = new Set();
const audit = [];

function matches(product, condition) {
  const { field, op, value } = condition;
  const actual = field.startsWith("@") ? product[field.slice(1)] : product.attributes[field];
  if (actual === undefined || actual === null) return false;
  if (op === "exists") return true;
  if (op === "eq") return norm(actual) === norm(value);
  if (op === "includes") return norm(actual).includes(norm(value));
  if (op === "oneOf") return value.some(option => norm(actual) === norm(option));
  if (op !== "min" && op !== "max") throw new Error("Unknown condition operation: " + op);
  const number = typeof actual === "number"
    ? actual
    : Number(actual.match(/^\d+(?:[.,]\d+)?(?=\s|$)/u)?.[0].replace(",", "."));
  if (!Number.isFinite(number)) throw new Error("Invalid numeric evidence for " + product.sku + " / " + field + ": " + actual);
  return op === "min" ? number >= value : number <= value;
}

const csv = value => '"' + String(value ?? "").replaceAll('"', '""') + '"';
const every = (product, conditions) => conditions.every(condition => matches(product, condition));
const format = value => JSON.stringify(value, null, 2) + "\n";

function materialize(split, rules) {
  const queries = [];
  for (const [productType, records] of Object.entries(rules)) {
    const candidates = products.filter(product => product.type === productType);
    if (candidates.length === 0) throw new Error("Unknown product type: " + productType);
    const fields = new Set(candidates.flatMap(product => Object.keys(product.attributes)));
    for (const record of records) {
      const id = split[0] + String(queries.length + 1).padStart(3, "0");
      const { query, queryGroup, kind, must, prefer = [], weak = [], rationale, anchor } = record;
      const normalized = norm(query);
      if (textSeen.has(normalized)) throw new Error("Repeated query between study splits: " + query);
      textSeen.add(normalized);
      const description = id + " " + query;
      for (const { field, op } of [...must, ...prefer, ...weak])
        if (field.startsWith("@") ? !(field.slice(1) in candidates[0]) : !fields.has(field) && !(kind === "missing_field" && op === "exists"))
          throw new Error("Unknown field " + field + " in " + description);

      const relevantProducts = [];
      for (const product of candidates) {
        if (every(product, must)) {
          relevantProducts.push({ sku: product.sku, relevanceGrade: every(product, prefer) ? 3 : 2 });
        } else if (weak.length && every(product, weak)) {
          relevantProducts.push({ sku: product.sku, relevanceGrade: 1 });
        }
      }
      relevantProducts.sort((left, right) => left.sku.localeCompare(right.sku, "en"));
      const counts = [1, 2, 3].map(grade => relevantProducts.filter(item => item.relevanceGrade === grade).length);
      if (queryGroup === "unanswerable") {
        if (relevantProducts.length) throw new Error("Unexpected matching SKU(s) in " + description + ": " + relevantProducts.map(row => row.sku).join(", "));
        if (kind === "missing_field" && !candidates.some(product => every(product, must.slice(0, -1))))
          throw new Error("A missing-field question must identify a product in " + description);
      } else if (!counts[1] && !counts[2]) {
        throw new Error("No verified match for " + description);
      }
      if (queryGroup === "exact") {
        if (counts[2] !== 1) throw new Error("Expected one exact match for " + description);
        const [{ sku }] = relevantProducts;
        if (exactSkuSeen.has(sku)) throw new Error("Repeated exact SKU across queries for " + description);
        exactSkuSeen.add(sku);
        if (kind === "sku" && !normalized.includes(norm(sku))) throw new Error("Expected SKU in " + description);
        if (anchor && (!matches(candidates.find(product => product.sku === sku), anchor) ||
          (kind === "model" && candidates.filter(product => matches(product, anchor)).length !== 1)))
          throw new Error("Model name or uniqueness is inconsistent in " + description);
      }

      const graded = relevantProducts.slice().sort((left, right) => right.relevanceGrade - left.relevanceGrade);
      const examples = graded.slice(0, 3).map(row => {
        const product = candidates.find(candidate => candidate.sku === row.sku);
        return row.sku + " " + product.name + " [" + row.relevanceGrade + "]";
      }).join(" | ");
      audit.push([split, id, queryGroup, productType, kind, query, ...counts, candidates.length - relevantProducts.length,
        examples, rationale, JSON.stringify(must), JSON.stringify(prefer), JSON.stringify(weak)].map(csv).join(","));
      queries.push({ id, queryGroup, productType, query, relevantProducts });
    }
  }
  return queries;
}

const pilotQueries = materialize("pilot", pilot);
const finalQueries = materialize("final", final);
if (pilotQueries.length !== 14 || finalQueries.length !== 91) throw new Error("Unexpected number of study queries.");
const files = {
  "pilot.json": format(pilotQueries),
  "final.json": format(finalQueries),
  "warmup.json": format(warmup),
  "annotation-audit.csv": [
    "split,id,queryGroup,productType,kind,query,grade1,grade2,grade3,grade0WithinType,exampleMatches,rationale,required,preferred,weak",
    ...audit, ""
  ].join("\n")
};
if (process.argv.includes("--check")) {
  for (const [name, contents] of Object.entries(files))
    if (readFileSync(join(output, name), "utf8") !== contents) throw new Error(name + " differs from the frozen rules.");
} else {
  mkdirSync(output, { recursive: true });
  for (const [name, contents] of Object.entries(files)) writeFileSync(join(output, name), contents);
}
for (const [split, queries] of [["pilot", pilotQueries], ["final", finalQueries]]) {
  const groups = Object.groupBy(queries, query => query.queryGroup);
  console.log(split, Object.fromEntries(Object.entries(groups).map(([group, items]) => [group, items.length])));
}
