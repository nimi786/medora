# Medora — Shared GitHub Workflow (3 collaborators)

How the group (Y. Sukirthan, M. Nimalraj, R. Savithkumar) shares one GitHub repository, works on separate branches and
merges through reviewed pull requests, so every member's **genuine** contribution is visible in the history.

## 1. The repository

| Item | Value |
|---|---|
| **Official team repository (since 6 Dec 2026)** | **https://github.com/nimi786/medora** (public, owner: `nimi786`) |
| Default branch | `main` |
| Earlier private repository | `savithdev/medora` (3–5 Dec 2026). No longer the team repository; nothing new is pushed there. |

The team agreed to change the stack from the earlier React / Express / MySQL plan to Angular 21, ASP.NET Core 10 and
SQL Server LocalDB. On 6 Dec 2026 the team made the public group repository `nimi786/medora` the official repository
(decision D22). It is **public**: the original university and client documents in `docs/` and `design-reference/` are
visible there (they were uploaded by the team), so never add real personal data, keys or secrets.

## 2. History (3 Dec 2026, kept for the record; it describes the earlier private repository)

No history was rewritten and nothing was force-pushed:

1. `58b7b3d` Phase 2 foundation and `6ba38c6` Phases 3–9 plus team handover were committed locally by R. Savithkumar
   (with the `Co-Authored-By: Claude …` trailer; see `ai-usage-log.md`).
2. The group repository's `main` (3 commits by nimi786) was fetched, and the two unrelated histories were joined on
   the branch `integration/medora-implementation` with a normal merge commit (`git merge --allow-unrelated-histories`).
   The two add/add conflicts (`README.md`, `.gitignore`) kept the Medora versions.
3. The obsolete root Angular SSR scaffold was removed in its own commit (`git rm`), so its history stays visible.
4. That branch was pushed as `main` to the new, empty private repository. `git log --graph` shows both histories.

On R. Savithkumar's PC the old repository is kept as a read-only remote called `group`, with pushing disabled:
```powershell
git remote -v
```
`group` shows `PUSH-DISABLED…` as its push address, and `origin` is `savithdev/medora`.

### Repository settings (owner: nimi786)
- **Settings → Collaborators → Add people:** the owner invites the other members by their GitHub usernames; each
  accepts the email invitation.
- **Protecting `main`:** public repositories can use branch rulesets on the free plan. Whether or not one is set, the
  team agrees: **never use `--force`**, and changes after the demo go through a pull request reviewed by another
  member (section 3).
- To point an existing clone at the official repository: `git remote set-url origin https://github.com/nimi786/medora.git`.

## 3. Everyday workflow (every member)

### Your Git identity (once per PC)
Use **your own** name and the email address of **your own** GitHub account:
```powershell
git config --global user.name "Your Name"
```
```powershell
git config --global user.email "you@example.com"
```
Sign in when Git first asks. Git Credential Manager comes with Git for Windows.

### Start a piece of work
```powershell
git switch main
```
```powershell
git pull
```
```powershell
git switch -c feature/MED-123-short-description
```
Branch names: `feature/…` for new features, `fix/…` for bug fixes, `docs/…` for documentation and `test/…` for
tests, each with the **JIRA key** (for example `MED-123`) so JIRA links the branch.

### Commit small, meaningful steps
```powershell
git status
```
```powershell
git add <the files you changed>
```
```powershell
git commit -m "MED-123 Add appointment reminder preview to reception dashboard"
```
- Read `git status` before every commit. **Never** commit `.mdf`/`.ldf`, `secrets.json`, `key-*.xml`, `.env`,
  `node_modules`, `bin`, `obj` or `.medora-run`. `.gitignore` blocks these, but check anyway.
- Never edit `docs/*.pdf`, `docs/*.pptx` or `design-reference/` (original sources; their hashes are in `decisions.md`).

### Share it and open a pull request
```powershell
git push -u origin feature/MED-123-short-description
```
On GitHub, open a pull request into `main` and fill in the template. Ask **another member** to review it. Before
merging: the reviewer runs it locally (`.\scripts\start.ps1`), the builds and tests pass, and comments are resolved.

### Keep your branch up to date
```powershell
git switch main
```
```powershell
git pull
```
```powershell
git switch feature/MED-123-short-description
```
```powershell
git merge main
```
Resolve any conflicts, run the tests, then push again. Don't use `git push --force` on shared branches.

### After merge
Delete the branch on GitHub (there's a button on the PR), then locally:
```powershell
git switch main
```
```powershell
git pull
```
```powershell
git branch -d feature/MED-123-short-description
```

## 4. Honest individual contributions

The module assesses *group* work, and Git history is evidence. Keep it truthful:

- **Each member commits their own work, from their own account.** Never commit on someone else's behalf, never change a
  commit's author or date, and never create commits to make a contribution look larger.
- Use `Co-authored-by: Name <email>` only when people genuinely worked on that change together (pair programming).
- **AI assistance is declared.** Commits written with an AI tool keep its `Co-Authored-By` trailer, and the work is
  recorded in `docs/ai-usage-log.md`. The person who commits is responsible for having reviewed and tested it.
- Code review is a real contribution: review comments, test results and demo rehearsal notes all count. They are
  visible on the pull requests.
- The current code (Phases 1–9) was produced in R. Savithkumar's Claude Code sessions. That is recorded as it is: in the
  Git history (author plus AI co-author trailer) and in `ai-usage-log.md`. It is **not** re-attributed to anyone else.

**Real work still open before 8 Dec 2026**, as a starting point for the team to divide. These are the open items from
`progress-tracker.md`, not a fixed allocation:

| Work item | Kind |
|---|---|
| Fresh-install verification on each member's own PC (team-setup-guide section 9), results recorded in a PR | Testing / docs |
| SignalR real-time notifications to replace 30 s polling (NFR-08, currently partial) | Feature |
| Bundle-size reduction (726 kB initial vs 500 kB budget) | Performance |
| Lighthouse / page-load measurement with documented conditions (NFR-02) | Testing |
| UI review against `design-reference/` on each portal; fix wording and visual issues found | UI |
| Extra tests for edge cases found during review | Testing |
| JIRA board update, demo rehearsal, final report sections and the AI usage declaration | Project management / docs |

## 5. Pull request checklist

The template in `.github/pull_request_template.md` appears automatically on every new PR:

- JIRA key and a short description of *what* and *why*.
- `dotnet build backend/Medora.slnx`, `dotnet test backend/Medora.slnx`, `npm.cmd --prefix frontend run build` and
  `npm.cmd --prefix frontend test -- --watch=false` pass.
- Screenshots for UI changes. The UI still matches the design tokens.
- No secrets, keys, database files or real personal data. Fictional demo data only.
- AI assistance declared if used.
