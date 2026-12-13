# SEAMLINE — agent instructions

## Project

Multi-tenant mini-CTRM for physical power and gas forwards, with coal cargo and gas storage. The .NET 10 backend is a modular monolith; the React UI is under `web/`. Keep README and `docs/ctrm-gap-analysis.md` accurate: a specified process is not necessarily implemented. REMIT output is a simplified XML stub, not a compliant implementation.

## Architecture and domain rules

- Modules live under `src/Modules/<Name>/` as an implementation project and a `<Name>.Contracts` project. Implementation namespaces use `Seamline.Modules.<Name>.Internal`.
- An implementation project may reference its own Contracts, SharedKernel, and Contracts of required modules. It must not reference another module's implementation. A Contracts project may reference only SharedKernel.
- Cross-module reads use query interfaces in Contracts. Cross-module notifications use MassTransit integration events. Do not call another module's internals.
- Do not add foreign keys across module schemas. A saga belongs to the module that owns the aggregate lifecycle it drives. See ADR-0008.
- Minimal API endpoints call application services directly; do not add MediatR. MassTransit is pinned to 8.5.10; read ADR-0009 before changing the version.
- Tenant-owned tables carry `tenant_id` and are protected by both EF Core query filters and PostgreSQL RLS. See ADR-0005.
- Money and volumes use `decimal`; make rounding explicit. See ADR-0007.
- Keep the clean-room boundary: use public specifications and domain knowledge only; do not copy employer or commercial CTRM/ETRM code, configuration, schemas, or business rules.
- The product scope is intentionally bounded. Read the relevant ADR/spec before changing commodity, pricing, storage, valuation, or REMIT behavior.

## Decisions and checks

- Record architectural decisions in `docs/adr/` using Context / Decision / Consequences. If a change must amend an accepted decision, add a new ADR and link both directions; do not silently rewrite the old one.
- Dated follow-ups from 2026-10-25; verify before relying on them: review the outbox-per-module revisit trigger in ADR-0037/0038/0040; the k3d ingress may reset after a cluster restart (port-forward is the workaround); TLS, Argon2id, k8s HPA/NetworkPolicy, and account-level rate limits were backlog candidates.
- Build: `dotnet build SeamlineCtrm.sln`
- Test: `dotnet test SeamlineCtrm.sln`
- Run API: `dotnet run --project src/Seamline.Api`
- Local PostgreSQL: `docker compose up -d`
- Add a migration with `dotnet ef migrations add <Name> --project src/Modules/<Module>/Seamline.Modules.<Module> --startup-project src/Seamline.Api`.
