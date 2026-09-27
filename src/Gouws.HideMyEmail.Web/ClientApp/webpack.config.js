const path = require("path");
const HtmlWebpackPlugin = require("html-webpack-plugin");
const ReactRefreshWebpackPlugin = require("@pmmmwh/react-refresh-webpack-plugin");

// webpack-cli's --mode never populates NODE_ENV, so derive development-ness from argv.mode.
// Keying React Refresh off NODE_ENV would inject $RefreshSig$ into a production bundle that has
// no refresh runtime, and the page would render blank.
module.exports = (_env, argv) => {
	const isDevelopment = argv.mode !== "production";

	return {
		mode: isDevelopment ? "development" : "production",
		entry: "./src/index.tsx",
		// No source maps in production: they'd publish the source. (eval-source-map is DEV-only; the
		// production CSP has no 'unsafe-eval'.)
		devtool: isDevelopment ? "eval-source-map" : false,
		output: {
			path: path.resolve(__dirname, "dist"),
			filename: isDevelopment ? "[name].js" : "[name].[contenthash:8].js",
			publicPath: "/",
			clean: true
		},
		resolve: {
			extensions: [".tsx", ".ts", ".js"]
		},
		module: {
			rules: [
				{
					test: /\.(ts|js)x?$/i,
					exclude: /node_modules/,
					use: {
						loader: "babel-loader",
						options: {
							plugins: [isDevelopment && require.resolve("react-refresh/babel")].filter(Boolean)
						}
					}
				},
				// Images `require`d by the HTML template (public/apple-touch-icon.png) are emitted
				// into dist as-is under a content hash, so they are served and cacheable in PROD.
				{
					test: /\.png$/i,
					type: "asset/resource",
					generator: { filename: "[name].[contenthash:8][ext]" }
				}
			]
		},
		// DEV: the browser always talks to the .NET host at
		// http://hidemyemail.gouws.devlocal:5180, which serves /api itself and forwards everything
		// else here via UseProxyToSpaDevelopmentServer. So this server proxies nothing, and the
		// HMR socket is addressed to the .NET port, which relays it. API calls stay relative
		// (/api/...), so the same bundle works same-origin in PROD (https://hidemyemail.example.org).
		devServer: {
			host: "hidemyemail.gouws.devlocal",
			port: 3180,
			server: { type: "http" },
			open: false,
			allowedHosts: ["hidemyemail.gouws.devlocal", "localhost"],
			historyApiFallback: true,
			// public/ only holds the HtmlWebpackPlugin template; serving it raw would shadow the
			// generated index.html (which carries the script tags).
			static: false,
			client: {
				overlay: { errors: true, warnings: false, runtimeErrors: true },
				webSocketURL: { hostname: "hidemyemail.gouws.devlocal", port: 5180, protocol: "ws" },
				reconnect: true
			},
			hot: "only",
			liveReload: false
		},
		plugins: [
			isDevelopment && new ReactRefreshWebpackPlugin(),
			// `favicon` emits public/favicon.svg next to the bundle and adds <link rel="icon">, so the
			// browser never falls back to requesting a missing /favicon.ico.
			new HtmlWebpackPlugin({ template: "./public/index.html", favicon: "./public/favicon.svg" })
		].filter(Boolean),
		performance: {
			// MUI + icons put the single app bundle over webpack's 244 KiB hint.
			hints: false
		}
	};
};
