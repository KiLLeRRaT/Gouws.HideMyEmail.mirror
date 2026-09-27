// Shared by babel-loader (webpack) and babel-jest. Babel strips types only; `npm run typecheck`
// (tsc --noEmit) is what enforces them.
module.exports = (api) => {
	const isTest = api.env("test");
	return {
		presets: [
			["@babel/preset-env", isTest ? { targets: { node: "current" } } : {}],
			["@babel/preset-react", { runtime: "automatic" }],
			"@babel/preset-typescript"
		]
	};
};
