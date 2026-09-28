#!/usr/bin/env bash
# Zažene ukaz; ob napaki izpiše vrstice z napakami kot GitHub opombo (vidna na PR-ju brez odpiranja dnevnika).
# Uporaba: .github/scripts/run.sh "Ime koraka" ukaz [argumenti…]
title=$1; shift
log=$(mktemp)
"$@" 2>&1 | tee "$log"
status=${PIPESTATUS[0]}
if [ "$status" -ne 0 ]; then
  summary=$(grep -E "error|Error|FAIL|Failed|failed|Assert|Expected|Actual|   at " "$log" | grep -v "warning" | awk '!seen[$0]++' | head -n 40)
  [ -z "$summary" ] && summary=$(tail -n 40 "$log")
  summary=${summary//'%'/'%25'}; summary=${summary//$'\r'/}; summary=${summary//$'\n'/'%0A'}
  echo "::error title=$title::$summary"
fi
exit "$status"
