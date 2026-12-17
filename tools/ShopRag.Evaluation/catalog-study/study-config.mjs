import { createHash } from "node:crypto";
import { createReadStream } from "node:fs";
import { join, relative } from "node:path";
import { fileURLToPath } from "node:url";

export const root = fileURLToPath(new URL("../../../", import.meta.url));
export const study = join(root, "docs/research/catalog-search-20261208");
export const snapshot = join(root, "tools/ShopRag.SeedData/data/shoprag-real-1000-20261206.json");
export const model = join(root, "models/multilingual-e5-large-quantized.onnx");
export const tokenizer = join(root, "models/sentencepiece.bpe.model");
export const database = "shoprag_real_1000_20261206_xlmr";
export const index = "shoprag-real-1000-20261206-xlmr";
export const elasticUrl = "http://127.0.0.1:9200";
export const relativeToRoot = path => relative(root, path).replaceAll("\\", "/");

export const embedding = {
  model: relativeToRoot(model), tokenizer: relativeToRoot(tokenizer),
  revision: "00fc3aeb3dbb95842de2ac1961d33c6319acf57b",
  tokenizerType: "XlmRoberta", dimensions: 1024, maxSequenceLength: 512, batchSize: 16
};

export function studyEnvironment() {
  const dbPassword = (process.env.SHOPRAG_STUDY_PG_PASSWORD ?? "change-me").replaceAll('"', '""');
  return {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: "Development",
    ConnectionStrings__DefaultConnection: "Host=127.0.0.1;Port=5432;Database=" + database + ';Username=shoprag;Password="' + dbPassword + '"',
    Elasticsearch__IndexName: index, Elasticsearch__Url: elasticUrl, Elasticsearch__Username: "", Elasticsearch__Password: "",
    Embedding__ModelPath: model, Embedding__TokenizerPath: tokenizer, Embedding__TokenizerType: embedding.tokenizerType,
    Embedding__Dimensions: String(embedding.dimensions), Embedding__MaxSequenceLength: String(embedding.maxSequenceLength),
    Embedding__BatchSize: String(embedding.batchSize)
  };
}

export async function hashFile(path) {
  const hash = createHash("sha256");
  for await (const chunk of createReadStream(path)) hash.update(chunk);
  return hash.digest("hex");
}
