#!/usr/bin/env bash
set -u

export DOTNET_CLI_UI_LANGUAGE=en-US
status=0
output=$(dotnet tool restore "$@" 2>&1) || status=$?
printf '%s\n' "$output"

if (( status == 0 )); then
  exit 0
fi

mismatch='The command "([^"]+)" specified in the tool manifest file is not contained in the package with Package Id [^[:space:]]+\. The commands contained in the package are (.+)\.'
while IFS= read -r line; do
  if [[ $line =~ $mismatch ]]; then
    commands=${BASH_REMATCH[2]}
    if [[ "$commands" != "${BASH_REMATCH[1]}" ]] &&
      grep -Fq "Available commands: $commands" <<< "$output"; then
      echo "Retrying .NET tool restore after the SDK reported another tool's commands (dotnet/sdk#53783)."
      exec dotnet tool restore "$@"
    fi
  fi
done <<< "$output"

exit "$status"
