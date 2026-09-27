/** @type {import('jest').Config} */
module.exports = {
	testEnvironment: "jsdom",
	transform: {
		"^.+\\.[tj]sx?$": "babel-jest"
	},
	setupFilesAfterEnv: ["<rootDir>/src/setupTests.ts"],
	testMatch: ["<rootDir>/src/**/*.test.{ts,tsx}"],
	clearMocks: true,
	restoreMocks: true
};
