import { mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { defineConfig } from "@playwright/test";

/**
 * E2E suite against the DEV topology: every request goes to .NET on :5180, which serves /api and
 * proxies everything else to the webpack dev server on :3180 (see docs/architecture/overview.md).
 *
 * Each run gets a throwaway SQLite DB + Data Protection key ring in a fresh OS temp dir, and a
 * fresh .NET process (so the in-memory Fake provider re-seeds its 2 importable + 1 drop rule).
 * State is therefore deterministic per run; specs are ordered with project dependencies:
 *   setup (auth states) -> sync (first sync must be the first import) -> everything else.
 *
 * Uses the system Chrome; Playwright's own browsers are never downloaded.
 */

// The config is also loaded by worker processes; they inherit this env var from the runner, so
// every process agrees on one temp dir.
if (!process.env.HME_E2E_DIR) {
	process.env.HME_E2E_DIR = mkdtempSync(path.join(tmpdir(), "hme-e2e-"));
}
const runDir = process.env.HME_E2E_DIR;

const baseURL = "http://hidemyemail.gouws.devlocal:5180";
const webProject = path.resolve(__dirname, "..");
const chromePath = process.env.HME_E2E_CHROME ?? "/usr/bin/google-chrome-stable";

export default defineConfig({
	testDir: "./e2e",
	fullyParallel: false,
	workers: 1,
	forbidOnly: !!process.env.CI,
	retries: 0,
	timeout: 30_000,
	expect: { timeout: 10_000 },
	reporter: [["list"], ["html", { open: "never" }]],
	use: {
		baseURL,
		trace: "retain-on-failure",
		screenshot: "only-on-failure",
		launchOptions: { executablePath: chromePath }
	},
	projects: [
		{ name: "setup", testMatch: /auth\.setup\.ts/ },
		{ name: "sync", testMatch: /sync\.spec\.ts/, dependencies: ["setup"] },
		{
			name: "chromium",
			testIgnore: [/auth\.setup\.ts/, /sync\.spec\.ts/],
			dependencies: ["sync"]
		}
	],
	webServer: [
		{
			// Build first so dotnet run doesn't build in parallel (-m:1), then run the http profile.
			command: `dotnet build "${webProject}" -m:1 && dotnet run --no-build --project "${webProject}" --launch-profile http`,
			url: `${baseURL}/healthz`,
			reuseExistingServer: false,
			timeout: 180_000,
			stdout: "ignore",
			stderr: "pipe",
			env: {
				ASPNETCORE_ENVIRONMENT: "Development",
				ConnectionStrings__HideMyEmail: `Data Source=${path.join(runDir, "hidemyemail.db")}`,
				DataProtection__KeysPath: path.join(runDir, "keys")
			}
		},
		{
			command: "npm start",
			cwd: __dirname,
			url: "http://hidemyemail.gouws.devlocal:3180/",
			reuseExistingServer: false,
			timeout: 120_000,
			stdout: "ignore",
			stderr: "pipe"
		}
	]
});
