# NuGet package ID prefix reservation

The plugin SDK's packages, `Codalus.Plugins.Abstractions`, `Codalus.Plugins.Testing` and `Codalus.Templates`, are on
nuget.org (pushed by every stable release since 0.10.0, [releasing.md](releasing.md#nugetorg)). A reserved `Codalus.*`
prefix gives them nuget.org's verified checkmark, the one the IDE's own NuGet manager shows (D39), and stops anyone
else from publishing a look-alike `Codalus.*` package. Reserving it is the maintainer's action; this page is the plan
and the request to send.

## Where things stand (2026-11-30)

- The organization **[`codalus-dev`](https://www.nuget.org/organization/codalus-dev)** (created 2026-11-30, the same
  name as the GitHub organization that owns the repository) owns the three packages, and the trusted publishing
  policy the `nuget` job uses is its own (steps 1 and 2, done 2026-11-30), so the project doesn't depend on one
  person's account. The request to reserve the prefix for the organization (step 3) was sent on 2026-11-30: what's
  left is nuget.org's answer, and step 4 after a grant.
- nuget.org has no other package that starts with `Codalus`: a search for `codalus` lists only these three.
- Plugins don't use the prefix: their IDs are `<publisher>.<name>` ([plugins.md](../plugins.md#publishing)), so the
  prefix can be private (only the organization publishes under it).

## Steps, in order

The reservation is granted to an owner, and only that owner's packages get the checkmark, so the organization must
own the packages and request the prefix. The trusted publishing policy moves with them, because a policy covers only
the packages its owner owns.

1. **Give the packages to the organization.** For each of the three packages: **Manage package → Owners**, add
   `codalus-dev`, and accept the request as the organization's administrator. Once the organization is listed as an
   owner, remove the personal account from the package's owners: it keeps its access as an administrator of the
   organization. (nuget.org doesn't transfer a package in one step; adding the new owner and then removing the old one
   is the transfer.)
2. **Move the trusted publishing policy.** Your name → **Trusted Publishing** → add a policy with **Policy Owner**
   `codalus-dev` and the same details as before ([releasing.md](releasing.md#nugetorg)): Repository Owner
   `codalus-dev`, Repository `codalus-ide`, Workflow File `pipeline.yml`, Environment `nuget`. Then delete the
   personal policy. The repository secret `NUGET_USER` doesn't change: it stays the personal account's profile name,
   the user who created the policy, who must remain a member of the organization (the policy goes inactive otherwise).
3. **Send the request** below to account@nuget.org from the email address of the account that administers
   `codalus-dev`. nuget.org asks for the owner's display name and the prefixes, and may ask more questions to confirm
   who you are.
4. **After the grant**, check that each package's page shows the checkmark, and that the IDE's NuGet manager shows it
   for them.

## How to name the organization in the request

- The owner is the **organization**: give its profile name, `codalus-dev`, and its URL
  (https://www.nuget.org/organization/codalus-dev). Don't ask for the personal account to be an owner of the prefix
  too: it publishes through the organization, and a prefix owned by one person is what the organization replaces.
- Say that you (the sender) are the organization's administrator, so nuget.org knows who may answer for it.
- Show that the organization owns what the prefix covers: the three packages, all already owned by `codalus-dev`
  (step 1 done before sending), and the GitHub organization of the same name that owns the source.
- Ask for a **private** prefix (not public: nobody else should publish under it) with **no delegation**.

## Request (to send to account@nuget.org)

> **Subject:** Package ID prefix reservation request: Codalus.\*
>
> Hello,
>
> I'd like to reserve the package ID prefix **`Codalus.*`** for the nuget.org organization **`codalus-dev`**
> (https://www.nuget.org/organization/codalus-dev). I'm its administrator.
>
> Codalus IDE is an open-source (MIT), cross-platform IDE for .NET: https://codalus.dev, source at
> https://github.com/codalus-dev/codalus-ide (the GitHub organization of the same name). The organization owns the
> project's packages, which are the only packages on nuget.org that use this prefix:
>
> - https://www.nuget.org/packages/Codalus.Plugins.Abstractions (the plugin API)
> - https://www.nuget.org/packages/Codalus.Plugins.Testing
> - https://www.nuget.org/packages/Codalus.Templates
>
> Plugin authors reference these packages, and the IDE's package manager shows nuget.org's verified checkmark, so a
> reserved prefix protects them from look-alike packages.
>
> - Prefix: `Codalus.*`, private (not public), with no delegation
> - Owner: the organization `codalus-dev`
> - Packages are published from GitHub Actions through trusted publishing, under a policy owned by `codalus-dev`
> - License: MIT
>
> Thank you,
> `<name>`

## Before sending (sent 2026-11-30)

- [x] The organization account, `codalus-dev` (2026-11-30).
- [x] The repository is public (2026-10-11).
- [x] The packages carry an author, a license expression and a project URL (`Directory.Build.props`). nuget.org's
      criteria ask that the packages' identifying properties, the author above all, be clear and consistent. The
      versions on nuget.org now were packed before the author was set and show the package ID as their author; each
      package's next version (a release pushes only a version that changed) shows `Codalus IDE contributors`.
- [ ] Two-factor authentication on the account that administers the organization.
- [x] Step 1: the organization owns the three packages (2026-11-30).
- [x] Step 2: the trusted publishing policy is the organization's (2026-11-30).

## History

On 2026-10-09 (M7) the IDE was Daedalus Studio, and nuget.org's `Daedalus.*` IDs already belonged to unrelated
packages (`Daedalus.Events.*`, `Daedalus.Commands.*`, `DaedalusCompiler`), so a `Daedalus.*` reservation would have
been refused; the plugin SDK moved to `DaedalusStudio.*` ([name-conflicts.md](name-conflicts.md)). The rename to
Codalus IDE (ADR 0056, 2026-10-13) made the prefix `Codalus.*`, which no one else used. The request waited for the
organization account, made on 2026-11-30.
