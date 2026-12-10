# Analyse surveys with Decision-1.1 on Global Standard

The experiment calls `Microsoft-Decision-1.1` on the Global Standard SKU, in a Foundry resource in South Africa North next to everything else. Decision-1 is being retired, with inference ending on 2027-02-04. Decision-1.1 is generally available in South Africa North, but only as Global Standard.

Global Standard lets Microsoft process the request (the survey topic and option texts) in any Azure region. FSG runs Decision-1 on Data Zone Standard in France Central, which keeps processing in the EU data zone. For a dev environment with test data, the experiment accepts the difference to keep one region and one deployment path. A production move needs its own decision between Global Standard close by and a Data Zone deployment elsewhere.

The analyzer's request, questions, thresholds and warning texts are unchanged from FSG. Only the deployment name moves to `decision-1-1`. Differences seen in live responses get recorded in the parity report, not tuned away.
