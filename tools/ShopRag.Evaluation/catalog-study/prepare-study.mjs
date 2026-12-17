import { execFileSync, spawn } from "node:child_process";
import { createWriteStream, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { performance } from "node:perf_hooks";
import { database, embedding, hashFile, index, model, relativeToRoot, root, snapshot, study, studyEnvironment, tokenizer } from "./study-config.mjs";
import { verifyCorpus } from "./verify-study-corpus.mjs";

const [setupId, extra] = process.argv.slice(2);
if (!/^setup-[a-z0-9-]+$/.test(setupId ?? "") || extra)
  throw new Error("Usage: node prepare-study.mjs <setup-id>, for example setup-01.");

const output = join(study, "setups", setupId);
mkdirSync(join(study, "setups"), { recursive: true });
mkdirSync(output);
const receipt = { status: "preparing", startedUtc: new Date().toISOString(), setupId, database, index, embedding };
const receiptPath = join(output, "setup.json");
const publish = () => writeFileSync(receiptPath, JSON.stringify(receipt, null, 2) + "\n");
publish();

const env = studyEnvironment();
const log = createWriteStream(join(output, "console.log"), { flags: "wx" });
async function seed(args) {
  const start = performance.now();
  const seedBinary = join(root, "tools/ShopRag.SeedData/bin/Release/net8.0/ShopRag.SeedData.dll");
  await new Promise((resolve, reject) => {
    const child = spawn("dotnet", [seedBinary, ...args], { cwd: root, env, stdio: ["ignore", "pipe", "pipe"] });
    child.stdout.on("data", chunk => { process.stdout.write(chunk); log.write(chunk); });
    child.stderr.on("data", chunk => { process.stderr.write(chunk); log.write(chunk); });
    child.on("error", reject);
    child.on("close", (code, signal) => code === 0 ? resolve() : reject(new Error("Seeder exited with " + (code ?? signal))));
  });
  return Math.round(performance.now() - start);
}

try {
  const hashes = {};
  for (const file of [snapshot, model, tokenizer, join(root, "src/ShopRag.Infrastructure/Search/OnnxEmbeddingService.cs")])
    hashes[relativeToRoot(file)] = await hashFile(file);
  receipt.inputHashes = hashes;
  const options = { cwd: root, encoding: "utf8" };
  const found = execFileSync("docker", ["compose", "exec", "-T", "postgres", "psql", "-U", "shoprag", "-d", "postgres", "-XAt",
    "-c", "SELECT 1 FROM pg_database WHERE datname = '" + database + "'"], options).trim();
  if (!found) {
    execFileSync("docker", ["compose", "exec", "-T", "postgres", "createdb", "-U", "shoprag", database], options);
  }
  console.log("Importing the frozen snapshot into " + database);
  receipt.importWallMs = await seed(["--import-real-catalog", snapshot]);
  publish();
  console.log("Building the study embeddings and lexical index. This may take several minutes.");
  receipt.rebuildWallMs = await seed(["--rebuild-catalog-indexes"]);
  receipt.corpus = await verifyCorpus(JSON.parse(readFileSync(snapshot, "utf8")));
  Object.assign(receipt, { status: "complete", completedUtc: new Date().toISOString() });
  publish();
  console.log("Verified " + receipt.corpus.comparedSkuCount + " products in the experimental indexes.");
} catch (error) {
  Object.assign(receipt, { status: "failed", stoppedUtc: new Date().toISOString(), error: error.message });
  publish();
  throw error;
} finally {
  await new Promise(resolve => log.end(resolve));
}
