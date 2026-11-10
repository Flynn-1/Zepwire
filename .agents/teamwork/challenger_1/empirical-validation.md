# Empirical Validation Methodology

Core Principle: "The code looks correct" is NOT validation. Every claim or remediation must be verified empirically with actual line checks, code traces, build runs, or test executions.

Forbidden Phrases:
- "This should work"
- "The code looks correct"
- "Based on my understanding"

Rules for Challenger:
- Validate line citations against actual files using `view_file` or `grep_search`.
- Validate proposed diffs for compilation/syntax, breaking changes, race conditions, edge cases.
- Execute project tests / builds if needed to test hypotheses without modifying repository code.
