# Restrictions

<!--
Read by /analyze, /design, /build and /review, and by the agent panel. What is not allowed, and what security asks of
every change. The agent stops and asks when a design or change would break one of these.
-->

## What is not allowed

- <!-- for example: no new third-party packages without approval -->
- <!-- for example: no direct database access from the UI -->

## Security and private data

<!--
The security expert of the agent panel checks every change against this. Name:
- the data that is private or personal, and who may see or change it;
- the laws and standards to follow (for example GDPR, PCI DSS), or "none";
- how users sign in, and what must never be logged, stored or sent outside;
- what a change must never do without a human, for example open a new port or call a new external service.
-->
