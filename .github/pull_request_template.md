## What and why
<!-- JIRA key (for example MED-123) and a short description of the change and the reason for it. -->

## How it was tested
- [ ] `dotnet build backend/Medora.slnx`
- [ ] `dotnet test backend/Medora.slnx` (uses the MedoraTest database)
- [ ] `npm.cmd --prefix frontend run build`
- [ ] `npm.cmd --prefix frontend test -- --watch=false`
- [ ] Ran it locally with `.\scripts\start.ps1` and checked the affected screens
<!-- Paste the test summary lines, and add screenshots for UI changes. -->

## Safety checklist
- [ ] No secrets, passwords, encryption keys (`key-*.xml`), `secrets.json`, `.env` or database files (`.mdf`/`.ldf`)
- [ ] Fictional data only; no real patient information
- [ ] `docs/*.pdf`, `docs/*.pptx` and `design-reference/` unchanged
- [ ] UI uses the existing design tokens and shared components
- [ ] Permissions are still enforced on the backend (not only hidden in the UI)

## AI assistance
- [ ] No AI tool was used, **or** it is declared below and in `docs/ai-usage-log.md`, and I reviewed and tested the output
