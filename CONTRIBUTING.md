# Contributing to SignetMail

Thanks for wanting to help. Before you spend real time on something, please read the two
short sections below: the contributor agreement is not optional, and an issue first saves
you from writing code that will not be merged.

## Before you write code

- **Open an issue first** for anything bigger than a typo, a translation fix or an obvious
  bug. Describe the problem before the solution. SignetMail deliberately stays small, and
  a feature that fits your organization may not fit the product.
- **Security problems do not go in issues.** See [SECURITY.md](SECURITY.md).
- This is a side project with one maintainer who has a day job. Review is measured in days
  or weeks, not hours. See [SUPPORT.md](SUPPORT.md).

## Contributor agreement (CLA)

SignetMail is dual-licensed: AGPL-3.0 for everyone, and a commercial licence for those who
cannot accept the AGPL (see [COPYRIGHT.md](COPYRIGHT.md)). That only works while a single
person holds the rights to the whole codebase. So:

> By submitting a contribution (a pull request, a patch, a code suggestion in an issue), you
> grant **Aljaž Eferl** a perpetual, worldwide, non-exclusive, irrevocable, royalty-free
> licence to use, reproduce, modify, publish, distribute and **sublicense** your
> contribution, and to **license it to third parties under any terms, including
> proprietary, commercial terms**, with the right to grant those rights onwards.
>
> You keep the copyright to your contribution. You are not giving it away — you are giving
> permission that is broad enough for the project to keep being licensed both ways.
>
> You confirm that: the contribution is your own work; you are entitled to grant this
> licence (in particular, your employer has no claim to it, or has permitted you to
> contribute); and you know the contribution is public and will be published under the
> AGPL and may also be included in commercially licensed versions.
>
> The contribution is provided as is, without warranty of any kind.

**How you agree.** Add this line to the description of your pull request, with your real
name and e-mail:

```
I agree to the SignetMail contributor agreement in CONTRIBUTING.md.
Signed-off-by: Ime Priimek <ime@example.com>
```

A pull request without that line cannot be merged, however good the code is. If you do not
want to accept these terms, you can still open an issue describing the problem and the fix
in words — that is useful and carries no conditions.

## Working on the code

```bash
dotnet build SignetMail.slnx            # API, core, agent
dotnet test                             # all tests; CI runs exactly this
cd src/signetmail-portal && npm ci && npm run build
cd docs && npm ci && npm run build      # also checks every link and anchor
node site/build.mjs                     # public website into deploy/cloud/site
```

Running locally: `deploy/local/` has a docker-compose for Docker Desktop
(`https://localhost:8443`). `src/SignetMail.Api/sample-users.json` gives you a directory
without a tenant, so you never need real company data to develop.

House rules:

- **Tests pass before you ask for a review.** A pull request is merged only on green CI.
- **Never commit real data.** No tenant IDs, no company addresses, no screenshots of a
  real organization, no certificates and no `.env` files. Examples use a fictional company
  (Primer d.o.o., Vzorčna ulica 12, `+386 1 555 01 xx`, `example.com`).
- **Keep the user-facing text bilingual.** Slovenian and English, through the existing i18n
  keys. A new string that exists in only one language is an incomplete change.
- Follow the style that is already in the file you are editing; there is no separate style
  guide.
- Commit messages and pull request descriptions in Slovenian or English, describing what
  changes for the user and why.

## What will not be merged

- A change that adds a dependency on a paid third-party service for a core function.
- Telemetry or analytics beyond the existing licence check.
- Anything that sends directory data, names or e-mail addresses anywhere outside the
  installation.
- Reformatting of files you have not otherwise changed.
