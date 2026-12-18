#!/usr/bin/env bash
set -euo pipefail
: "${TEST_RESULTS_DIRECTORY:?TEST_RESULTS_DIRECTORY is required}"

shopt -s nullglob
merged_reports=("$TEST_RESULTS_DIRECTORY"/merged/*.trx)
if (( ${#merged_reports[@]} > 0 )); then
    echo "Publishing merged TRX reports, including their coverage attachments."
    echo '##vso[task.setvariable variable=BackendTestResultsPattern]merged/*.trx'
    "${PYTHON:-python3}" "$(dirname "${BASH_SOURCE[0]}")/align-trx-result-files.py" "${merged_reports[@]}" ||
        echo '##vso[task.logissue type=warning]Could not align merged TRX result files; their attachments may be skipped.'
else
    echo "No merged report found; publishing available per-project reports."
    echo '##vso[task.setvariable variable=BackendTestResultsPattern]**/*.trx'
fi

merged_coverage=("$TEST_RESULTS_DIRECTORY"/merged/*.coverage)
if (( ${#merged_coverage[@]} > 0 )); then
    echo "Publishing the merged coverage report explicitly to the pipeline coverage UI."
    echo '##vso[task.setvariable variable=BackendCoveragePattern]merged/*.coverage'
else
    echo "No merged coverage found; publishing available per-project coverage reports."
    echo '##vso[task.setvariable variable=BackendCoveragePattern]*.coverage'
fi
