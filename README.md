# 🔌 Enterprise Microsoft Dataverse — C# Plugin Solutions

> **Architect Level:** Senior / Principal | **Platform:** Microsoft Dataverse, Dynamics 365  
> **Author:** Mohammed Anees | **Company:** Halyse Technologies  
> **Companion Repo:** [dataverse-enterprise-solutions](https://github.com/Mohammed-Anees-star/dataverse-enterprise-solutions) (JavaScript)

---

## Overview

This repository contains **five production-ready, enterprise-grade C# Plugin solutions** for Microsoft Dataverse. These are the **server-side counterpart** to the JavaScript form scripts — enforcing business logic at the **platform level**, regardless of whether changes come from the UI, API, Flow, or another plugin.

> **Key difference from JavaScript:**  
> JavaScript runs in the browser — users or API callers can bypass it.  
> Plugins run inside the Dataverse server pipeline — **nothing bypasses them.**

---

## 🧠 Core Concepts Covered

| Concept | Where Used |
|---------|-----------|
| `IPlugin` interface + `Execute` method | All solutions |
| Pre-Validation / Pre-Operation / Post-Operation stages | All solutions |
| `IPluginExecutionContext` — Target, PreImage, PostImage | All solutions |
| `IOrganizationService` — CRUD + Execute | All solutions |
| `ITracingService` — structured logging | All solutions |
| Early-bound vs late-bound entities | All solutions |
| `InvalidPluginExecutionException` — blocking with user message | Sol 1, 2, 3 |
| Pre-Image & Post-Image registration | Sol 4 |
| Depth check — preventing infinite loops | All solutions |
| `OrganizationRequest` / `ExecuteMultipleRequest` | Sol 2, 5 |
| `HttpClient` in plugins — external REST calls | Sol 5 |
| Unit testing with FakeXrmEasy | Tests |
| Plugin Registration Tool (PRT) step configs | All solutions |

---

## 📦 Solutions Index

| # | Solution | Entity | Message | Stage | Business Purpose |
|---|----------|--------|---------|-------|-----------------|
| 1 | [Account Governance](#solution-1) | account | Create, Update | Pre-Operation | Enforce segment, territory, credit rules server-side |
| 2 | [Opportunity Revenue](#solution-2) | opportunity | Create, Update | Pre-Operation | Auto-calculate weighted revenue, validate pipeline |
| 3 | [Case SLA Engine](#solution-3) | incident | Create, Update, SetState | Pre/Post-Operation | Set SLA deadlines, trigger escalations |
| 4 | [Field-Level Audit Log](#solution-4) | Multiple | Update | Post-Operation | Capture every field change to audit entity |
| 5 | [External Integration](#solution-5) | Multiple | Create, Update | Post-Operation | Push to ERP/external system via HTTP |

---

## 🗂️ Repository Structure

```
dataverse-plugin-solutions/
├── README.md
├── Halyse.Dataverse.Plugins.sln          ← Visual Studio Solution
├── shared/
│   ├── PluginBase.cs                      ← Abstract base class (all plugins inherit this)
│   ├── PluginContext.cs                   ← Strongly-typed context wrapper
│   ├── EntityExtensions.cs                ← Extension methods for Entity operations
│   ├── Constants.cs                       ← Shared entity/field/option set constants
│   └── SecureConfigHelper.cs              ← Secure + unsecure config reader
├── solution-1-account-governance-plugin/
│   ├── AccountGovernancePlugin.cs
│   └── PluginRegistration.xml
├── solution-2-opportunity-revenue-plugin/
│   ├── OpportunityRevenuePlugin.cs
│   └── PluginRegistration.xml
├── solution-3-case-sla-plugin/
│   ├── CaseSlaPlugin.cs
│   ├── CaseEscalationPlugin.cs
│   └── PluginRegistration.xml
├── solution-4-audit-log-plugin/
│   ├── AuditLogPlugin.cs
│   ├── AuditLogPlugin.config.cs
│   └── PluginRegistration.xml
├── solution-5-external-integration-plugin/
│   ├── ExternalIntegrationPlugin.cs
│   ├── IntegrationPayloadBuilder.cs
│   └── PluginRegistration.xml
├── tests/
│   ├── AccountGovernancePluginTests.cs
│   ├── OpportunityRevenuePluginTests.cs
│   └── AuditLogPluginTests.cs
└── docs/
    ├── plugin-pipeline-explained.md
    ├── deployment-guide.md
    └── debugging-guide.md
```

---

## 🚀 Quick Start

### Prerequisites
- Visual Studio 2022 (or VS Code + .NET 8 SDK)
- Microsoft.CrmSdk.CoreAssemblies NuGet package
- Plugin Registration Tool (PRT) — part of XrmToolBox
- Dataverse / D365 environment (v9.x+)

### Build & Deploy
```bash
# 1. Open solution in Visual Studio
Halyse.Dataverse.Plugins.sln

# 2. Restore NuGet packages
dotnet restore

# 3. Build (Release mode — required for signing)
dotnet build --configuration Release

# 4. Register assembly in Dataverse
# Open Plugin Registration Tool → Connect → Register Assembly
# Select: bin/Release/Halyse.Dataverse.Plugins.dll
# Isolation Mode: Sandbox
# Location: Database

# 5. Register steps (see each solution's PluginRegistration.xml)
```

### NuGet Packages Required
```xml
<PackageReference Include="Microsoft.CrmSdk.CoreAssemblies" Version="9.0.2.52" />
<PackageReference Include="Microsoft.CrmSdk.XrmTooling.CoreAssembly" Version="9.1.1.32" />
<PackageReference Include="FakeXrmEasy.9" Version="2.5.1" />  <!-- For tests -->
<PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.8.0" />
<PackageReference Include="xunit" Version="2.6.6" />
```

---

## 🔑 The Plugin Pipeline — Visual Reference

```
USER / API / FLOW triggers an operation (e.g., Account Update)
        │
        ▼
┌─────────────────────────────────────────────────────────┐
│  DATAVERSE PLATFORM PIPELINE                            │
│                                                         │
│  Stage 10 — Pre-Validation                              │
│    • Runs before security checks                        │
│    • Can throw to block operation                       │
│    • No transaction — DB changes won't rollback         │
│                                                         │
│  Stage 20 — Pre-Operation   ← MOST COMMON              │
│    • After security, before DB write                    │
│    • Can MODIFY Target entity before it's saved         │
│    • Throw InvalidPluginExecutionException to block     │
│                                                         │
│  ──── DATABASE WRITE ────────────────────────────────   │
│                                                         │
│  Stage 40 — Post-Operation  ← FOR SIDE EFFECTS         │
│    • After DB write                                     │
│    • Record already saved — use for related record ops  │
│    • Still in transaction (synchronous plugins)         │
│                                                         │
└─────────────────────────────────────────────────────────┘
```

---

## 📄 License

MIT License — Free to use, adapt, and deploy in your organization.

---

*Built with ❤️ by Halyse Technologies | Microsoft Partner*
