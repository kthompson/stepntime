# Agent identities

Coding agents used to push and open pull requests as Kevin, so Kevin couldn't approve their PRs: GitHub never lets an author approve their own PR. Agents now act on GitHub through their own identities, and Kevin reviews, approves and merges.

| Persona | Job | GitHub identity | Credential |
|---|---|---|---|
| **Cora** | Coding: commits, pushes, opens PRs, comments | Machine account `stepntime-cora` | Classic personal access token, `public_repo` scope only |
| **Sarah** | Security review | GitHub App `stepntime-sarah` (acts as `stepntime-sarah[bot]`) | App private key, exchanged for one-hour installation tokens |
| **Alex** | Architecture review | GitHub App `stepntime-alex` (acts as `stepntime-alex[bot]`) | Same as Sarah |

The helper in [`tools/agent-identity`](https://github.com/kthompson/stepntime/tree/main/tools/agent-identity) reads the credentials from `~/.config/stepntime/` and sets up `gh` and `git` for one identity at a time. It never prints a token. The rules for agents are in [`AGENTS.md`](https://github.com/kthompson/stepntime/blob/main/AGENTS.md#github-identities).

## Why this shape

- **One free machine account.** GitHub's [Terms of Service (B.3)](https://docs.github.com/en/site-policy/github-terms/github-terms-of-service#3-account-requirements) allow one free machine account in addition to your personal account. A human (Kevin) accepts the terms for it and is responsible for what it does. Cora uses that account. Sarah and Alex are GitHub Apps, which have no such limit and need no extra email, password or 2FA.
- **Classic token for Cora.** Fine-grained tokens can only reach repositories owned by the token's own account or an organization it belongs to. `kthompson/stepntime` is owned by another personal account, so a fine-grained token for Cora can't select it. Because the repository is public, the classic `public_repo` scope is enough. Cora is a collaborator only on this repository, so in practice the token can write only here. Revisit this if the repository moves to an organization (then use a fine-grained token) or becomes private (then use `repo`).
- **No `workflow` scope for Cora.** Without it, GitHub rejects any push from Cora that changes `.github/workflows/`, so agents can't change CI behind Kevin's back. When a task needs a workflow change, the agent describes it in the PR or an issue, and Kevin makes that change himself.
- **Kevin's approval is what branch protection relies on.** Sarah and Alex post review findings, approvals and change requests. Once `main` requires one approval with no bypass, Kevin's approval is the one that unlocks the merge. Approvals only count from people with write access to the repository, and Kevin has it as the owner.

## 1. Create Cora's machine account

1. Pick an email address for Cora. Each GitHub account needs its own address. Plus-addressing works with most providers, for example `you+stepntime-cora@example.com`, and the mail still arrives in your inbox.
2. Open a private browser window, which keeps your own session signed in, and sign up at <https://github.com/signup> with:
   - **Username:** `stepntime-cora`. If it's taken, pick another login and change `login` for `cora` in [`tools/agent-identity/src/config.ts`](https://github.com/kthompson/stepntime/blob/main/tools/agent-identity/src/config.ts).
   - **Email:** the address from step 1.
   - **Password:** a new random password, kept in your password manager.
3. Verify the email address.
4. Under **Settings → Public profile**, set **Name** to `Cora`. Set **Bio** to something like `Coding agent for kthompson/stepntime, operated by @kthompson.` so people can see who is responsible for the account. An avatar is optional.
5. Under **Settings → Emails**, turn on **Keep my email addresses private**. The helper commits with Cora's `noreply` address anyway.

## 2. Turn on two-factor authentication

Still signed in as Cora:

1. Go to **Settings → Password and authentication → Enable two-factor authentication**.
2. Use an authenticator app (TOTP), or a passkey kept with your own.
3. Save the recovery codes in your password manager next to Cora's password.

The apps don't need this step: they have no password and authenticate with their private keys.

## 3. Invite Cora as a collaborator

1. As **kthompson**, open <https://github.com/kthompson/stepntime/settings/access> and choose **Add people**. Add `stepntime-cora`.

   Repositories owned by a personal account have only one collaborator level, and it includes write access. That's what Cora needs to push branches and open PRs.
2. As **Cora**, accept the invitation from the email or from <https://github.com/kthompson/stepntime/invitations>.

## 4. Create Cora's token

As **Cora**:

1. Go to **Settings → Developer settings → Personal access tokens → Tokens (classic) → Generate new token (classic)**.
2. **Note:** `stepntime agent helper`.
3. **Expiration:** 90 days. The helper warns two weeks before a token expires.
4. **Scopes:** tick only **`public_repo`**. Leave **`workflow`** and everything else unticked.
5. Generate the token and keep the page open for the next step. GitHub shows the token only once.

## 5. Save Cora's token

Run these in **bash**. From PowerShell, wrap each line in `bash -c '…'`.

```sh
install -d -m 700 ~/.config/stepntime
(umask 077 && cat > ~/.config/stepntime/cora-token)   # paste the token, press Enter, then Ctrl-D
chmod 600 ~/.config/stepntime/cora-token
```

Pasting into `cat` keeps the token out of your shell history and process list. Close the token page afterwards.

## 6. Create the Sarah and Alex apps

As **kthompson**, do the following once for `sarah` and once for `alex`:

1. Go to **Settings → Developer settings → GitHub Apps → New GitHub App**.
2. Fill in:
   - **GitHub App name:** `stepntime-sarah` (or `stepntime-alex`). App names are unique across GitHub. If one is taken, pick another and update `login` in `config.ts`.
   - **Description:** `Sarah: security review for kthompson/stepntime` (or `Alex: architecture review…`).
   - **Homepage URL:** `https://github.com/kthompson/stepntime`.
   - **Webhook:** untick **Active**. The review gate polls, so no webhook URL is needed.
3. Under **Repository permissions**, set:
   - **Pull requests:** Read and write (post reviews and comments)
   - **Issues:** Read and write (labels and comments)
   - **Contents:** Read-only
   - **Metadata:** Read-only (GitHub selects this automatically)

   Leave everything else, including **Workflows**, at **No access**.
4. **Where can this GitHub App be installed?** Choose **Only on this account**, then **Create GitHub App**.
5. On the app's page, copy the **App ID**, a number, and save it. It isn't secret:

   ```sh
   echo 123456 > ~/.config/stepntime/sarah-app-id   # use the real App ID
   ```

6. Under **Private keys**, choose **Generate a private key**. Your browser downloads a `.pem` file. Move it into place and lock it down:

   ```sh
   mv ~/Downloads/stepntime-sarah.*.private-key.pem ~/.config/stepntime/sarah-key.pem
   chmod 600 ~/.config/stepntime/sarah-key.pem
   ```

7. Optionally, upload an avatar under **Display information** so the reviews are easy to tell apart.
8. Choose **Install App** in the sidebar, then **Install** on your account. Pick **Only select repositories** and select `stepntime`.

When you're done, `~/.config/stepntime/` should contain:

```text
cora-token        (600)
sarah-app-id      sarah-key.pem (600)
alex-app-id       alex-key.pem  (600)
```

The helper also writes `run/<name>-token` files with mode 600. Each one holds the latest one-hour installation token for an app.

## 7. Verify

From a checkout of the repository, with Node.js 24:

```sh
node tools/agent-identity/src/cli.ts check
```

It checks each identity and prints `OK`, `WARN` or `FAIL` for each item, never the token:

```text
Cora (cora, coding, user stepntime-cora)
  OK   authenticates as stepntime-cora
  OK   has write access to kthompson/stepntime
  OK   scopes: public_repo
  OK   token expires 2027-03-26
  OK   commits as Cora <123+stepntime-cora@users.noreply.github.com>
Sarah (sarah, security review, app stepntime-sarah)
  OK   acts as stepntime-sarah[bot]
  OK   installed on kthompson/stepntime with pull_requests:write, issues:write, contents:read, metadata:read
Alex (alex, architecture review, app stepntime-alex)
  …
OK
```

What it checks:

- Credential files exist and only their owner can read them.
- Cora's token authenticates as the configured login and has write access to the repository. It warns about the `workflow` scope, any scope beyond `public_repo`, and expiry within 14 days.
- Each app's key matches the configured app. The app is installed on the repository, and it can mint a token with exactly the permissions above.

`check` exits non-zero if anything fails. Once all three identities pass, the coordinator can require one approval on `main`.

## Using an identity

Each agent tool call starts a fresh shell, so set up the identity in the same command that uses it:

```sh
eval "$(node tools/agent-identity/src/cli.ts env cora)" && git push -u origin HEAD && gh pr create --fill
```

Or run a single command as an identity. This form also works from PowerShell:

```sh
node tools/agent-identity/src/cli.ts run cora -- gh pr comment 42 --body "Rebased on main."
```

`env cora` sets:

- `GH_TOKEN` and `GITHUB_TOKEN`, read from the token file inside the shell (`"$(cat -- file)"`). The token never appears in a command line or in the helper's output.
- `GIT_AUTHOR_*` and `GIT_COMMITTER_*` set to `Cora <id+stepntime-cora@users.noreply.github.com>`.
- A git credential helper for `https://github.com`, added to `GIT_CONFIG_PARAMETERS`. It replaces every other helper, including your own, and reads the token file only when git pushes or fetches. Remote URLs stay plain `https://github.com/...` with no token in them.
- `GIT_TERMINAL_PROMPT=0` and empty askpass programs, so git can't prompt for, or fall back to, other credentials.

`env sarah` and `env alex` mint a fresh installation token and set `GH_TOKEN` to it. They also install a credential helper that refuses all credentials, so reviewers can't push.

**If anything fails,** `env` prints a script that sets `GH_TOKEN` to a dead placeholder, makes git refuse credentials, prints the reason, and exits non-zero. That stops any `&&` chain. A command that runs anyway gets an authentication error instead of acting as Kevin.

## Rotating and revoking

| Credential | Lifetime | Renew |
|---|---|---|
| Cora's token | 90 days. `check` warns 14 days ahead, and GitHub also emails Cora's address before it expires. | As Cora: **Settings → Developer settings → Tokens (classic)** → the token → **Regenerate token**. Keep the 90-day expiry. Overwrite `cora-token` as in step 5, then run `check`. |
| App private keys | No expiry. | Rotate yearly or whenever you suspect a leak. On the app's page, **Generate a private key**, replace `<name>-key.pem`, run `check`, then delete the old key on the app's page. |
| Installation tokens | One hour. | Automatic: every `env`, `run` and `check` mints a new one. |

**If a credential leaks,** revoke it first: delete Cora's token, or delete the app key. Then create a replacement. GitHub's secret scanning also revokes classic tokens pushed to public repositories automatically.

**To retire an identity,** remove `stepntime-cora` from the repository's collaborators, or uninstall the app. Then delete its files from `~/.config/stepntime/`.
