import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
	plugins: [react()],
	server: {
		host: "127.0.0.1",
		allowedHosts: [".ts.net"],
		proxy: {
			"/api": {
				target: process.env.API_HTTPS || process.env.API_HTTP,
				changeOrigin: true,
			},
		},
	},
});
