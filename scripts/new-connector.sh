#!/usr/bin/env bash
# Scaffold a new connector folder from an existing one.
#
# Usage: scripts/new-connector.sh <new-name> <template-connector>
# Example: scripts/new-connector.sh sms-delivery webhookdelivery
set -euo pipefail

if [[ $# -ne 2 ]]; then
  echo "usage: $0 <new-connector-name> <template-connector-name>" >&2
  exit 1
fi

new_name="$1"
template="$2"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
src="$root/functions/$template"
dst="$root/functions/$new_name"

if [[ ! -d "$src" ]]; then
  echo "template connector '$template' not found under functions/" >&2
  exit 1
fi
if [[ -e "$dst" ]]; then
  echo "functions/$new_name already exists" >&2
  exit 1
fi

pascal_new=$(echo "$new_name" | sed -E 's/(^|-)([a-z])/\U\2/g')
pascal_old=$(echo "$template" | sed -E 's/(^|-)([a-z])/\U\2/g')

cp -r "$src" "$dst"
find "$dst" -depth -name "*${pascal_old}*" | while read -r path; do
  newpath="${path//$pascal_old/$pascal_new}"
  mv "$path" "$newpath"
done

grep -rl "$template" "$dst" | xargs -r sed -i "s/${template}/${new_name}/g"
grep -rl "$pascal_old" "$dst" | xargs -r sed -i "s/${pascal_old}/${pascal_new}/g"
rm -rf "$dst"/{bin,obj} "$dst"/tests/*/{bin,obj}

echo "created functions/$new_name from $template — review connector.yaml, README.md and Options/ before using it"
