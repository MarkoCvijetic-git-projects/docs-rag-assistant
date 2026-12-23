# ADR-0008: gpt-5.5 as the LLM judge for answer-quality evals

- **Status:** Accepted
- **Date:** 2026-12-21
- **Issue:** #16

## Context

The answer-quality evals (SPEC §13.2) score groundedness, relevance, completeness / equivalence and citation accuracy with an LLM judge (`Microsoft.Extensions.AI.Evaluation.Quality`). SPEC §13.3 requires the judge to use a **fixed model**: scores from different judges are not comparable, so changing the judge invalidates every recorded baseline.

The judge needs:

- **To be independent of the answer model.** A model that grades its own answers tends to rate them higher (self-preference bias). The answer model is `gpt-5.4-mini` (ADR-0005).
- **To be stronger than the answer model.** A judge has to notice a claim the sources don't support, which is the mistake a small model makes.
- **A long lifecycle.** The judge should outlive the answer model, so that the answer model can be upgraded and compared against the same judge.

Candidates on Microsoft's model retirement schedule (checked on 2026-12-21, page dated 2026-12-16). All are GA and offered as Global Standard in Sweden Central:

| Model | Version | Retirement | Notes |
|---|---|---|---|
| `gpt-5.4-mini` | 2026-03-17 | 2027-09-21 | The answer model itself |
| `gpt-5.4` | 2026-03-05 | 2027-09-02 | Same generation as the answer model; retires before it |
| `gpt-5.5` | 2026-04-24 | 2027-10-26 | A newer generation; outlives the answer model |
| `gpt-6-sol` | 2026-09-22 | 2028-03-11 | Longest lifecycle, but Microsoft's pages don't define what the `sol` / `luna` / `terra` / `astra` variants mean |

The Azure pricing page showed no prices on 2026-12-21, so prices are taken from the portal when the deployment is created.

## Decision

- The judge is **`gpt-5.5`** (version 2026-04-24), Global Standard, deployment name **`judge`**, in the same Foundry account as `chat` and `embedding`.
- Only the eval runner uses `judge`. The API never calls it.
- The judge's responses are cached on disk by the evaluation library (`enableResponseCaching`), and so are the answers. The cache key covers the prompt and the deployment name, not the model behind the deployment: after changing a deployment's model, the eval runs with `--no-cache`.
- Every eval report records the judge deployment and the model ID returned by the service.

## Alternatives considered

- **`gpt-5.4-mini`, the answer model.** No new deployment and the lowest cost, but the model would grade its own answers, and a small model is a less consistent judge.
- **`gpt-5.4`.** Stronger than mini, but the same generation as the answer model, and it retires first.
- **`gpt-6-sol`.** The longest lifecycle, but the variant's tier and price are undocumented, so the choice couldn't be justified.

## Consequences

- ✅ The judge is a different and stronger model than the one it grades
- ✅ The judge retires after the answer model, so upgrading the answer model before 2027-09-21 can be measured against the same judge
- ⚠️ A third deployment needs quota in the region. Its capacity is a Bicep parameter (`judgeCapacityK`)
- ⚠️ A larger model costs more per token. Caching makes a rerun on unchanged answers free, so the cost is paid once per new answer set
- ⚠️ `gpt-5.5` retires on 2027-10-26. Replacing the judge means re-scoring the baseline with the new judge before comparing new results
- 🔁 If eval costs turn out higher than expected, the judge can be revisited, with the baseline re-scored
