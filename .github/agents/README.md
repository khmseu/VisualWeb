# Atlas agents

These profiles are adapted from
[Copilot Atlas](https://github.com/bigguy345/Github-Copilot-Atlas) at commit
`bd8c11e94b661e7e3c365359ddb937a9449a2cef`; see `ATLAS-LICENSE.txt`.
The complete suite is included because its orchestrators refer to the
specialized agents.

Atlas coordinates implementation and review; Prometheus creates plans.
Oracle and Explorer research, Sisyphus implements, Code-Review reviews, and
Frontend-Engineer handles UI work. Atlas requests plan and commit approval;
Prometheus writes plan files. These are upstream workflow
choices, not repository-wide requirements.

The profiles use common tool aliases and inherit the selected model instead of
pinning upstream model names. Environment-specific delegation references were
generalized, and the Explorer's parallel-tool requirement and unrelated
CustomNPC review instructions were removed. The
profiles originate in VS Code; tool availability, subagent delegation and
handoffs vary by Copilot environment. In particular, GitHub cloud ignores
VS Code handoffs and unsupported tools. They have not been verified by running
the orchestration in VS Code or Copilot cloud; reload the IDE if needed.
