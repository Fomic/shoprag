import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { database, index, elasticUrl } from "./study-config.mjs";

const client = ["compose", "exec", "-T", "postgres", "psql", "--no-password", "-X", "-At", "-v", "ON_ERROR_STOP=1", "-U", "shoprag", "-d", database];

const query = String.raw`
WITH catalog AS (
    SELECT
        p."Id" AS id, p."Sku" AS sku, p."Name" AS name, p."Brand" AS brand, p."Description" AS description,
        c."Name" AS category, t."Name" AS type, p."Price" AS price, p."StockQuantity" AS "stockQuantity",
        p."DiscountStartsAt" AS "discountStart", p."DiscountEndsAt" AS "discountEnd", p."OriginalPrice" AS "originalPrice",
        vector_dims(p."Embedding") AS dimensions, md5(p."Embedding"::text) AS "vectorDigest",
        (SELECT jsonb_object_agg(a."Name", a."Value") FROM "ProductAttributes" a WHERE a."ProductId" = p."Id") AS attributes
    FROM "Products" p
    JOIN "Categories" c ON c."Id" = p."CategoryId"
    JOIN "ProductTypes" t ON t."Id" = p."ProductTypeId"
)
SELECT json_build_object(
    'database', current_database(),
    'version', current_setting('server_version'),
    'pgvector', (SELECT extversion FROM pg_extension WHERE extname = 'vector'),
    'hnswEfSearch', current_setting('hnsw.ef_search', true),
    'hnswIterativeScan', current_setting('hnsw.iterative_scan', true),
    'enableSeqscan', current_setting('enable_seqscan'),
    'indexes', (SELECT json_agg(indexdef ORDER BY indexname) FROM pg_indexes WHERE tablename = 'Products'),
    'productCount', (SELECT count(*) FROM "Products"),
    'products', (SELECT json_agg(catalog ORDER BY sku) FROM catalog)
);
`;
const planSql = String.raw`
EXPLAIN (FORMAT JSON, COSTS OFF)
SELECT p."Id" FROM "Products" p LEFT JOIN "ProductTypes" t ON t."Id" = p."ProductTypeId"
WHERE p."Embedding" IS NOT NULL
ORDER BY p."Embedding" <=> (SELECT "Embedding" FROM "Products" WHERE "Embedding" IS NOT NULL ORDER BY "Sku" LIMIT 1)
LIMIT 10;
`;

const psql = sql => JSON.parse(execFileSync("docker", client, {
  encoding: "utf8", input: "BEGIN READ ONLY;\n" + sql + "\nROLLBACK;\n", maxBuffer: 16 * 1024 * 1024
}).replace(/^BEGIN\r?\n|\r?\nROLLBACK\s*$/gu, ""));
const hash = value => createHash("sha256").update(value).digest("hex");
const sorted = object => Object.fromEntries(Object.entries(object).sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0));
const documentText = p => [
  p.name, "SKU: " + p.sku, "Бренд: " + p.brand, "Категорія: " + p.category, "Тип: " + p.type,
  ...Object.entries(sorted(p.attributes)).map(([field, value]) => field + ": " + value),
  p.description
].join("\n");

async function elastic(path, body) {
  const response = await fetch(elasticUrl + path, {
    ...(body ? { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) } : {}),
    signal: AbortSignal.timeout(30000)
  });
  if (!response.ok) throw new Error("Elasticsearch preflight returned HTTP " + response.status + " for " + path);
  return response.json();
}

export async function verifyCorpus(snapshot) {
  const [{ version }, settings, mapping, found] = await Promise.all([
    elastic("/"),
    elastic("/" + index + "/_settings"),
    elastic("/" + index + "/_mapping"),
    elastic("/" + index + "/_search", { size: 1000, track_total_hits: true, query: { match_all: {} } })
  ]);
  const { products, ...postgres } = psql(query);
  if (postgres.database !== database || postgres.productCount !== 1000 || products.length !== 1000 ||
      found.timed_out || found._shards.failed > 0 || found.hits.total.value !== 1000 || found.hits.hits.length !== 1000) {
    throw new Error("Expected an isolated database and Elasticsearch index with exactly 1000 records.");
  }

  const lookup = new Map(products.map(product => [product.sku, product]));
  const indexed = new Map(found.hits.hits.map(hit => [hit._source.sku, hit._source]));
  if (lookup.size !== 1000 || indexed.size !== 1000) throw new Error("One backend contains duplicate SKUs.");
  const textDigests = [];
  const vectorDigests = [];
  for (const expected of snapshot.products) {
    const row = lookup.get(expected.sku);
    const es = indexed.get(expected.sku);
    for (const field of ["sku", "name", "brand", "description", "type", "category", "price", "stockQuantity"])
      if (row?.[field] !== expected[field]) throw new Error("PostgreSQL mismatch for " + expected.sku + "/" + field);
    if (JSON.stringify(sorted(row.attributes)) !== JSON.stringify(sorted(expected.attributes)) ||
        row.dimensions !== 1024 || !row.vectorDigest || row.discountStart !== null || row.discountEnd !== null ||
        row.originalPrice !== null) {
      throw new Error("PostgreSQL attributes, embedding or discount state mismatch for " + expected.sku);
    }
    const searchable = documentText(expected);
    if (es?.id !== row.id || es.catalogText !== searchable || es.name !== expected.name || es.description !== expected.description)
      throw new Error("Elasticsearch document mismatch for " + expected.sku);
    textDigests.push(expected.sku + " " + hash(searchable));
    vectorDigests.push(expected.sku + " " + row.vectorDigest);
  }
  return {
    postgres: { ...postgres, representativeVectorPlan: psql(planSql) },
    elasticsearch: { index, version: version.number, settings: settings[index].settings, mappings: mapping[index].mappings },
    comparedSkuCount: snapshot.products.length,
    searchableTextSha256: hash(textDigests.sort().join("\n")),
    storedVectorTextDigestSha256: hash(vectorDigests.sort().join("\n"))
  };
}
