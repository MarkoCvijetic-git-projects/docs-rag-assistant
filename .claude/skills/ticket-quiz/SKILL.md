---
name: ticket-quiz
description: Before closing ANY ticket/issue in this repo (before merging its PR, closing the issue or saying the ticket is done), publish an interactive quiz artifact with questions about the architecture and how the app works, so Marko can check he understood everything. Use also when the user asks for a quiz on a ticket.
---

# Ticket quiz

Marko builds this project to learn AI engineering on .NET/Azure and to defend it in interviews. A ticket is **not done** until he has passed a short quiz about what the ticket changed and how it fits the whole system.

## When

At the end of every ticket: after the work is committed and the PR is open, **before** the PR is merged or the issue closed. Never close the ticket in the same turn as publishing the quiz. Wait for his answers.

## 1. Write the questions

6–8 questions in **Serbian**, with technical terms kept in English (chunk, embedding, retrieval, Managed Identity…).

- **4–6 `choice` questions**: 3–4 options each, exactly one correct, plausible distractors (common misconceptions, not jokes). The `why` explains the correct answer **and** why the tempting wrong option is wrong, and names the place in the repo (`docs/SPEC.md §10.1`, `src/...`, ADR number).
- **2 `open` questions**: "explain in your own words" / interview style ("Intervjuer te pita: zašto ...?"). `key` lists 3–5 points a good answer contains.

Focus, in this order:
1. **Why** decisions were made (trade-offs, rejected alternatives, ADRs)
2. **How data and requests flow** through the system (which component calls which, in what order, with what identity)
3. What this ticket changed and how it connects to earlier/later tickets
4. Failure modes and security (what happens if X fails, how leakage is prevented)

Avoid trivia (exact numbers, package names) unless the number *is* the point (e.g. groups overage at 200).

## 2. Build the page

1. Copy `.claude/skills/ticket-quiz/template.html` to `.claude/quizzes/<issue>-<short-slug>.html` (folder is git-ignored).
2. Replace only the object between `/*QUIZ_DATA*/` and `/*END_QUIZ_DATA*/`:

```js
const QUIZ = {
  id: "1-spec",              // unique, stable - used as the localStorage key
  issue: 1,
  title: "SPEC.md",          // short topic
  intro: "One sentence on what this quiz checks.",
  questions: [
    { type: "choice", q: "...", options: ["...", "...", "..."], answer: 0, why: "..." },
    { type: "open", q: "...", hint: "optional guidance", key: ["point", "point"] }
  ]
};
```

Do not change the rest of the template (look, theme, copy button). The quiz text is plain JS strings, so escape quotes properly.

## 3. Publish

Publish with `mcp__claude-artifacts__publish_files`: `files: [{as: "index.html", path: <absolute path>}]`, `title: "Kviz #<issue> <topic>"`, `icon: "quiz"`. If the artifacts guide has not been read this session, read `guide` topic `pages` first. Give Marko the link in one line.

## 4. Review his answers

Marko presses **Kopiraj odgovore za Claude-a** and pastes the result into the chat. Then:

- For wrong `choice` answers: explain the concept again briefly, with a different angle or example than the `why`.
- For `open` answers: say what is right, what is missing compared with `key`, and give a short model answer he could say in an interview.
- If there are significant gaps (2+ wrong or a weak open answer), offer 2–3 follow-up questions in the chat before closing.
- When he is satisfied, **ask** before merging the PR / closing the issue.
