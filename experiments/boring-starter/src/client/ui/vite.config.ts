import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

export default defineConfig({
	plugins: [react()],
	server: {
		host: "127.0.0.1",
		proxy: {
			"/v1": {
				target: process.env.API_HTTPS || process.env.API_HTTP,
				changeOrigin: true,
			},
			"/client-config.json": {
				target: process.env.API_HTTPS || process.env.API_HTTP,
				changeOrigin: true,
			},
		},
	},
});
