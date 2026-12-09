# Keep analysis provider authentication and resilience explicit

The Foundry resource accepts Microsoft Entra authentication. Deployed callers use managed identity and local callers use developer credentials. Pin the tenant to account for developers signed in to several tenants, and reuse tokens because some developer credentials acquire a fresh token for each call. Provision model deployments after child resource creation because Foundry rejects concurrent account updates. The France Central deployment was selected for EU data-zone availability when the model was unavailable for new deployments in South Africa North.

Survey analysis replaces the inherited HTTP resilience pipeline with one that permits a longer call and avoids repeating provider work. Buffer the request to send Content-Length because Foundry rejects chunked request bodies. Buffer responses inside the resilience pipeline so timeouts, circuit breaking and the shared concurrency limit cover the response body.

Decision-1 thresholds come from labelled surveys. Complete option lists sometimes score 0.13–0.22 and genuinely incomplete lists score below 0.10 under the model's scoring. Plain preferences can score up to about 0.65 on missing context, whereas real context vacuums score near 1. An unclear shape represents uncertainty and does not justify recommending a different response shape.
