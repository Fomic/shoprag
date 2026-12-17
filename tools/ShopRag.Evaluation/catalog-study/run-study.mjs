import { execFileSync, spawn } from "node:child_process";
import { createWriteStream, mkdirSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { cpus, totalmem, platform, arch, release } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { embedding, hashFile, model, relativeToRoot, root, snapshot, study, studyEnvironment, tokenizer } from "./study-config.mjs";
import { verifyCorpus } from "./verify-study-corpus.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const fixture = name => join(study, "fixtures", name);
const binary = join(root, "tools/ShopRag.Evaluation/bin/Release/net8.0/ShopRag.Evaluation.dll");
const seed = 1729;
const [split, runId, setupId, extra] = process.argv.slice(2);
if (!["pilot", "final"].includes(split) || !new RegExp("^" + split + "-[a-z0-9-]+$").test(runId ?? "") ||
    !/^setup-[a-z0-9-]+$/.test(setupId ?? "") || extra)
  throw new Error("Usage: node run-study.mjs <pilot|final> <run-id> <setup-id>, for example pilot pilot-02 setup-01.");

const output = join(study, "runs", runId);
const definition = fixture(split + ".json");
const warmup = fixture("warmup.json");
const publishJson = (name, value) => writeFileSync(join(output, name), JSON.stringify(value, null, 2) + "\n");
const json = path => JSON.parse(readFileSync(path, "utf8"));
const setupPath = join(study, "setups", setupId, "setup.json");
const setup = json(setupPath);
if (setup.status !== "complete" || setup.embedding?.tokenizerType !== embedding.tokenizerType)
  throw new Error("Prepare the study indexes with the corrected XLM-RoBERTa tokenizer first.");

execFileSync(process.execPath, [join(here, "generate-catalog-queries.mjs"), "--check"], { cwd: root, stdio: "inherit" });
if (split === "final") {
  const runs = readdirSync(join(study, "runs"), { withFileTypes: true });
  if (!runs.some(entry => {
    if (!entry.isDirectory() || !entry.name.startsWith("pilot-")) return false;
    try {
      const run = json(join(study, "runs", entry.name, "study-run.json"));
      return run.status === "complete" && run.setupId === setupId &&
        run.corpus.storedVectorTextDigestSha256 === setup.corpus.storedVectorTextDigestSha256;
    }
    catch { return false; }
  })) throw new Error("Complete a pilot run before measuring the frozen final set.");
}
mkdirSync(join(study, "runs"), { recursive: true });
mkdirSync(output);
const startedUtc = new Date().toISOString();
const manifest = { status: "preparing", split, runId, setupId, startedUtc };
publishJson("study-run.json", manifest);

try {
  console.log("Checking the frozen PostgreSQL catalog and Elasticsearch index.");
  const corpus = await verifyCorpus(json(snapshot));
  if (corpus.storedVectorTextDigestSha256 !== setup.corpus.storedVectorTextDigestSha256 ||
      corpus.searchableTextSha256 !== setup.corpus.searchableTextSha256 ||
      corpus.elasticsearch.settings.index.uuid !== setup.corpus.elasticsearch.settings.index.uuid)
    throw new Error("Current indexes do not match the requested setup receipt.");
  const inputPaths = [snapshot, definition, warmup, fixture("annotation-audit.csv"), model, tokenizer, binary,
    setupPath, join(here, "study-config.mjs"), join(here, "prepare-study.mjs"),
    join(here, "catalog-query-rules.mjs"), join(here, "generate-catalog-queries.mjs"), join(here, "verify-study-corpus.mjs"),
    join(here, "run-study.mjs"), join(root, "tools/ShopRag.Evaluation/EvaluationRunner.cs"),
    join(root, "tools/ShopRag.Evaluation/SearchEvaluationRunner.cs"),
    join(root, "src/ShopRag.Application/Evaluation/SearchEvaluationMetrics.cs"),
    ...["CatalogSearchText", "ElasticSearchService", "PgVectorSearchService", "OnnxEmbeddingService"].map(name =>
      join(root, "src/ShopRag.Infrastructure/Search", name + ".cs"))];
  const inputHashes = {};
  for (const file of inputPaths) inputHashes[relativeToRoot(file)] = await hashFile(file);
  for (const [path, expected] of Object.entries(setup.inputHashes))
    if (inputHashes[path] !== expected) throw new Error("An embedding input differs from the setup receipt: " + path);

  const [dockerCpus, dockerMemory] = execFileSync("docker", ["info", "--format", "{{.NCPU}} {{.MemTotal}}"], { encoding: "utf8" }).trim().split(" ").map(Number);
  const trials = split === "pilot" ? 2 : 6;
  const env = studyEnvironment();
  const args = [binary, "search", definition, "--output-dir", output, "--warmup-file", warmup,
    "--top-k", "10", "--min-relevant-grade", "2", "--trials", String(trials), "--seed", String(seed)];

  Object.assign(manifest, {
    status: "running",
    invocation: "node " + relativeToRoot(join(here, "run-study.mjs")) + " " + split + " " + runId + " " + setupId,
    cli: "dotnet " + args.map(arg => arg.includes(root) ? relativeToRoot(arg) : arg).join(" "),
    inputHashes,
    corpus,
    embedding,
    host: {
      cpu: cpus()[0]?.model, logicalProcessors: cpus().length, memoryBytes: totalmem(), platform: platform(), arch: arch(),
      osRelease: release(), node: process.version, dotnetSdk: execFileSync("dotnet", ["--version"], { encoding: "utf8" }).trim(),
      dockerCpus, dockerMemory
    }
  });
  publishJson("study-run.json", manifest);
  console.log("Corpus verified. Starting measured search and writing to " + relativeToRoot(output));
  const log = createWriteStream(join(output, "console.log"), { flags: "wx" });
  try {
    const result = await new Promise((resolve, reject) => {
      const child = spawn("dotnet", args, { env, cwd: root, stdio: ["ignore", "pipe", "pipe"] });
      child.stdout.on("data", chunk => { process.stdout.write(chunk); log.write(chunk); });
      child.stderr.on("data", chunk => { process.stderr.write(chunk); log.write(chunk); });
      child.on("error", reject);
      child.on("close", (code, signal) => resolve({ code, signal }));
    });
    if (result.code !== 0) throw new Error("Evaluation exited with " + (result.code ?? result.signal));
  } finally {
    await new Promise(resolve => log.end(resolve));
  }
  const cliRun = json(join(output, "run.json"));
  const expected = cliRun.parameters.queryCount * trials * 2;
  if (cliRun.status !== "complete" || cliRun.measuredRows !== expected)
    throw new Error("The CLI did not persist all expected measurements.");

  const after = await verifyCorpus(json(snapshot));
  if (corpus.searchableTextSha256 !== after.searchableTextSha256 ||
      corpus.storedVectorTextDigestSha256 !== after.storedVectorTextDigestSha256 ||
      corpus.elasticsearch.settings.index.uuid !== after.elasticsearch.settings.index.uuid ||
      JSON.stringify(corpus.elasticsearch.mappings) !== JSON.stringify(after.elasticsearch.mappings))
    throw new Error("Corpus indexes changed during measurement. Retain this run for diagnosis only.");

  const artifactHashes = {};
  for (const file of ["console.log", "results.csv", "rankings.jsonl", "summary.csv", "report.md", "run.json"])
    artifactHashes[file] = await hashFile(join(output, file));
  Object.assign(manifest, { status: "complete", completedUtc: new Date().toISOString(), expectedMeasurements: expected, artifactHashes });
  publishJson("study-run.json", manifest);
  console.log("Saved and verified " + expected + " measurements in " + relativeToRoot(output));
} catch (error) {
  Object.assign(manifest, { status: "failed", stoppedUtc: new Date().toISOString(), error: error.message });
  publishJson("study-run.json", manifest);
  throw error;
}
