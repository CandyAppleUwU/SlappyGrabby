#!/usr/bin/env bash
# Puts the props' files (props/*.prop) up where the plugin fetches them from: a release of their own, named in the list that's in each zip. Run by publish.yml
# before the zips go out, so nobody gets a plugin whose props aren't there yet: it fails, and nothing is published, if one is missing or isn't what the list says.
# What's up already stays as it is and is never taken down: older versions of the plugin still ask for theirs.
#   GH_TOKEN=... REPO=owner/name bash tools/props_release.sh [zip or list...]
# If it doesn't say: latest.zip, testing.zip, and source's own list - so the props of a build that isn't out yet can be up before it, and tried.
set -euo pipefail
shopt -s inherit_errexit
: "${REPO:?which repository}"
zips=("$@"); [ ${#zips[@]} -gt 0 ] || zips=(latest.zip testing.zip source/Props/props.list)
batch=${BATCH:-30} pause=${PAUSE:-25}                    # (GitHub takes about 80 uploads a minute from one)
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT

# (a zip made on Windows may have Props\\props.list in it: read either way)
inside() {
  python3 - "$1" "$2" <<'PY'
import sys, zipfile
z = {n.replace('\\', '/'): n for n in zipfile.ZipFile(sys.argv[1]).namelist()}
if sys.argv[2] == 'clean': sys.exit(any(n.endswith(('.prop', 'RpProps.pack')) for n in z))
if 'Props/props.list' not in z: sys.exit(1)
sys.stdout.buffer.write(zipfile.ZipFile(sys.argv[1]).read(z['Props/props.list']))
PY
}

# Each release there is a list for, and what it's to have: name, size, sha256
for zip in "${zips[@]}"; do
  [ -f "$zip" ] || continue
  if [[ $zip == *.list ]]; then cp "$zip" "$work/list"; else inside "$zip" list > "$work/list" || { echo "$zip: no list of props in it (a version from before)"; continue; }; fi
  tag=$(tr -d '\r' < "$work/list" | sed -n '2s/^release //p')
  [[ $tag =~ ^[a-z0-9-]+$ ]] || { echo "::error::$zip: its list names no release" >&2; exit 1; }
  if [[ $zip != *.list ]] && ! inside "$zip" clean; then echo "::error::$zip has the props' files in it: built with WithProps, or into a folder with an older build in it" >&2; exit 1; fi
  tr -d '\r' < "$work/list" | awk 'NR > 2 && NF == 5 { print $1 "_" $2 ".prop\t" $3 "\t" $5 }' >> "$work/want.$tag"
done

# What a release has: name, size, sha256 (or nothing, from before GitHub said it), state, number
has() {
  gh api --paginate "repos/$REPO/releases/$1/assets?per_page=100" --jq '.[] | [.name, .size, ((.digest // "") | sub("^sha256:"; "")), .state, .id] | @tsv'
}
# Of those wanted, the ones that aren't up as they should be: name, and the number of the one that's in the way. (By the file's name, not NR == FNR: a release
# with nothing in it yet is an empty file)
missing() {
  awk -F'\t' 'FILENAME == ARGV[1] { size[$1] = $2; sha[$1] = $3; state[$1] = $4; id[$1] = $5; next }
    { ok = ($1 in size) && state[$1] == "uploaded" && size[$1] == $2 && (sha[$1] == "" || sha[$1] == $3); if (!ok) print $1 "\t" (($1 in id) ? id[$1] : "") }' "$work/has" "$work/wanted"
}

for want in "$work"/want.*; do
  [ -f "$want" ] || continue
  tag=${want##*/want.}
  sort -u "$want" > "$work/wanted"
  id=$(gh api "repos/$REPO/releases/tags/$tag" --jq .id 2>/dev/null || true)
  if [ -z "$id" ]; then
    gh release create "$tag" --repo "$REPO" --title "Props" --latest=false --notes "The props' models. The plugin downloads them by itself: there's nothing to install from here." >/dev/null
    id=$(gh api "repos/$REPO/releases/tags/$tag" --jq .id)
  fi
  for try in 1 2 3; do
    has "$id" > "$work/has"
    missing > "$work/missing"
    [ -s "$work/missing" ] || break
    echo "$tag: $(wc -l < "$work/missing") to put up"
    while IFS=$'\t' read -r name old; do
      sha=$(awk -F'\t' -v n="$name" '$1 == n { print $3 }' "$work/wanted")
      [ -f "props/$name" ] || { echo "::error::props/$name isn't up yet, and not in props/ here: put it into the release $tag first (tools/PropPieces/README.md)" >&2; exit 1; }
      [ "$(sha256sum "props/$name" | cut -d' ' -f1)" = "$sha" ] || { echo "::error::props/$name isn't the one on the list" >&2; exit 1; }
      if [ -n "$old" ]; then gh api -X DELETE "repos/$REPO/releases/assets/$old" >/dev/null; fi   # (an upload that broke off)
      printf 'props/%s\n' "$name"
    done < "$work/missing" > "$work/files"
    while mapfile -t some < <(head -n "$batch" "$work/files") && [ ${#some[@]} -gt 0 ]; do
      gh release upload "$tag" "${some[@]}" --repo "$REPO" >/dev/null || echo "some of them didn't go up: again in a moment"
      sed -i "1,${#some[@]}d" "$work/files"
      [ ! -s "$work/files" ] || sleep "$pause"
    done
    [ "$try" = 3 ] || sleep "${AGAIN:-5}"
  done
  has "$id" > "$work/has"
  missing > "$work/missing"
  if [ -s "$work/missing" ]; then echo "::error::$tag: still missing $(cut -f1 "$work/missing" | tr '\n' ' ')" >&2; exit 1; fi
  up=$(wc -l < "$work/has")
  echo "$tag: all $(wc -l < "$work/wanted") there, $up files in all"
  if [ "$up" -gt 900 ]; then echo "::warning::$tag has $up files, and a release holds 1000: give the next list another release (PropPieces split ... props-2)"; fi
done
