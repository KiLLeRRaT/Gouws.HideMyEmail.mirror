import js from "@eslint/js";
import globals from "globals";
import reactPlugin from "eslint-plugin-react";
import reactHooksPlugin from "eslint-plugin-react-hooks";
import tseslint from "@typescript-eslint/eslint-plugin";
import tsParser from "@typescript-eslint/parser";

export default [
	js.configs.recommended,
	{
		files: ["**/*.{js,jsx,ts,tsx}"],
		languageOptions: {
			ecmaVersion: 2022,
			sourceType: "module",
			parser: tsParser,
			parserOptions: { ecmaFeatures: { jsx: true } },
			globals: { ...globals.browser, ...globals.node, ...globals.jest }
		},
		settings: { react: { version: "detect" } }
	},
	{
		files: ["**/*.{js,jsx,ts,tsx}"],
		plugins: {
			react: reactPlugin,
			"react-hooks": reactHooksPlugin,
			"@typescript-eslint": tseslint
		},
		rules: {
			...reactHooksPlugin.configs.recommended.rules,
			...reactPlugin.configs.recommended.rules,
			...tseslint.configs.recommended.rules,
			eqeqeq: ["error", "smart"],
			curly: ["warn", "all"],
			"no-undef": 0,
			"no-unused-vars": 0,
			"@typescript-eslint/no-unused-vars": ["error", { argsIgnorePattern: "^_" }],
			"@typescript-eslint/no-explicit-any": "error",
			"react/prop-types": 0,
			"react/react-in-jsx-scope": 0,
			"react/self-closing-comp": 1,
			"react/jsx-boolean-value": 1
		}
	},
	{
		ignores: ["node_modules/**", "dist/**", "public/**", "coverage/**"]
	}
];
