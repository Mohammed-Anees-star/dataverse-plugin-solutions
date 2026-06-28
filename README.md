<div align="center">
<h1>Enterprise Dataverse Plugin Solutions</h1>
<strong>Five mission-critical C# plugin architectures hardened for CIO-grade governance across Microsoft Dataverse.</strong>
<p>
<a href="https://github.com/Mohammed-Anees-star/dataverse-plugin-solutions"><img src="https://img.shields.io/github/license/Mohammed-Anees-star/dataverse-plugin-solutions?color=blue" alt="License"></a>
<a href="https://github.com/Mohammed-Anees-star/dataverse-plugin-solutions"><img src="https://img.shields.io/github/last-commit/Mohammed-Anees-star/dataverse-plugin-solutions?logo=github" alt="Last Commit"></a>
<a href="https://github.com/Mohammed-Anees-star/dataverse-plugin-solutions"><img src="https://img.shields.io/github/repo-size/Mohammed-Anees-star/dataverse-plugin-solutions?color=informational" alt="Repo Size"></a>
<a href="https://github.com/Mohammed-Anees-star/dataverse-plugin-solutions"><img src="https://img.shields.io/github/languages/top/Mohammed-Anees-star/dataverse-plugin-solutions?color=yellow" alt="Primary Language"></a>
<a href="https://github.com/Mohammed-Anees-star/dataverse-plugin-solutions"><img src="https://img.shields.io/github/stars/Mohammed-Anees-star/dataverse-plugin-solutions?style=social" alt="Stars"></a>
</p>
</div>

## 🎯 Overview
Halyse Technologies packages five server-side Microsoft Dataverse plugins engineered for enterprise architects who demand airtight governance, predictable telemetry, and zero bypass of business rules. Each assembly executes inside the Dataverse pipeline, enforcing compliance for transactions originating from forms, integrations, Power Automate, or custom APIs. Architected around `PluginBase`, `PluginContext`, and `SecureConfigHelper`, these plugins align with .NET Framework 4.6.2, FakeXrmEasy.9 test automation, and structured logging ready for Application Insights.

## 📦 Solutions Table
| # | Name | Description | Key Tech | Path |
|---|------|-------------|----------|------|
| 1 | Account Governance Plugin | Enforces segmentation, credit policy, uniqueness, and territory logic server-side | `PluginBase`, `PluginContext`, `EntityExtensions`, Pre-Op stage | `solution-1-account-governance-plugin/AccountGovernancePlugin.cs` |
| 2 | Opportunity Revenue Plugin | Calculates weighted revenue, forecasts, and pipeline hygiene on the server | `ExecuteMultipleRequest`, OptionSet orchestration, Win message handling | `solution-2-opportunity-revenue-plugin/OpportunityRevenuePlugin.cs` |
| 3 | Case SLA Engine | Guarantees SLA deadlines, escalation tiers, and resolution compliance | Priority matrix resolution, SetState handling, Pre/Post images | `solution-3-case-sla-plugin/CaseSlaPlugin.cs` |
| 4 | Audit Log Plugin | Generic field-level auditing into custom entity with batching | Secure config parsing, ExecuteMultiple batching, depth override | `solution-4-audit-log-plugin/AuditLogPlugin.cs` |
| 5 | External Integration Plugin | Pushes Dataverse events to ERP via resilient HTTP orchestration | HttpClient resiliency, payload builder, secure config secrets | `solution-5-external-integration-plugin/ExternalIntegrationPlugin.cs` |

## 🏗️ Architecture
```mermaid
flowchart LR
    subgraph SharedLayer[Shared Infrastructure]
        PluginBase[[PluginBase.cs]]
        PluginContext[[PluginContext.cs]]
        EntityExtensions[[EntityExtensions.cs]]
        SecureConfig[[SecureConfigHelper.cs]]
        Constants[[Constants.cs]]
    end

    subgraph Plugins[Plugin Assemblies]
        AccountPlugin[Account Governance]
        OpportunityPlugin[Opportunity Revenue]
        CasePlugin[Case SLA Engine]
        AuditPlugin[Audit Log]
        IntegrationPlugin[External Integration]
    end

    subgraph Platform[Dataverse Pipeline]
        PreValidation[Stage 10 Pre-Validation]
        PreOperation[Stage 20 Pre-Operation]
        Database[(Dataverse Data Store)]
        PostOperation[Stage 40 Post-Operation]
    end

    SharedLayer --> Plugins
    PreValidation --> PreOperation --> Database --> PostOperation

    AccountPlugin --> PreOperation
    OpportunityPlugin --> PreOperation
    CasePlugin --> PreOperation
    AuditPlugin --> PostOperation
    IntegrationPlugin --> PostOperation

    IntegrationPlugin --> AzureFunctions[(Azure Functions / ERP Webhooks)]
    AuditPlugin --> AuditEntity[(new_auditlog)]
    CasePlugin --> SLAQueue[(SLA Queues & Notifications)]
```

## 🚀 Tech Stack
![C#](https://img.shields.io/badge/C%23-239120?logo=c-sharp&logoColor=white) ![.NET Framework](https://img.shields.io/badge/.NET%20Framework-512BD4?logo=dotnet&logoColor=white) ![Dataverse](https://img.shields.io/badge/Microsoft%20Dataverse-0078D4?logo=microsoft&logoColor=white) ![Dynamics 365](https://img.shields.io/badge/Dynamics%20365-002050?logo=microsoft-dynamics-365&logoColor=white) ![FakeXrmEasy](https://img.shields.io/badge/FakeXrmEasy-007ACC?logo=visualstudio&logoColor=white) ![Azure Functions](https://img.shields.io/badge/Azure%20Functions-0062AD?logo=azure-functions&logoColor=white) ![Application Insights](https://img.shields.io/badge/Application%20Insights-7200CA?logo=azuredevops&logoColor=white)

## 🗂️ Project Structure
```text
.
├── README.md
├── Halyse.Dataverse.Plugins.sln
├── Halyse.Dataverse.Plugins.csproj
├── shared/
│   ├── PluginBase.cs
│   ├── PluginContext.cs
│   ├── EntityExtensions.cs
│   ├── Constants.cs
│   └── SecureConfigHelper.cs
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
    ├── deployment-guide.md
    ├── debugging-guide.md
    └── plugin-pipeline-explained.md
```

## 🛠️ Getting Started
### Prerequisites
- Windows workstation with Visual Studio 2022 and .NET Framework 4.6.2 developer pack.
- Microsoft Dataverse / Dynamics 365 environment (v9.x+) with Plugin Registration Tool access.
- Azure subscription for Application Insights/Azure Functions if deploying integration workflows.
- Environment variable secrets for ERP endpoints stored in Dataverse secure configuration.

### Deployment Steps
1. Clone the repository and restore packages.
   ```bash
   git clone https://github.com/Mohammed-Anees-star/dataverse-plugin-solutions.git
   cd dataverse-plugin-solutions
   nuget restore Halyse.Dataverse.Plugins.sln
   ```
2. Build the solution in Release mode to produce a signed assembly.
   ```bash
   msbuild Halyse.Dataverse.Plugins.sln /p:Configuration=Release
   ```
3. Launch the Plugin Registration Tool, connect to your Dataverse org, and register `bin/Release/Halyse.Dataverse.Plugins.dll` in sandbox isolation.
4. For each solution folder, import the `PluginRegistration.xml` to create steps with correct messages, stages, and secure/unsecure configs.
5. Update environment-specific values (thresholds, endpoints) via Dataverse environment variables or secure configuration entries.
6. Run the FakeXrmEasy unit tests to validate business rules before deployment.
   ```bash
   dotnet test --configuration Release
   ```
7. Promote through DEV → TEST → PROD using solution layering and GitHub Actions or Azure DevOps pipelines to maintain ALM compliance.

## ⚡ Key Patterns Demonstrated
- Structured plugin inheritance via `PluginBase` delivering depth control, telemetry, and error handling out-of-the-box.
- `PluginContext` abstraction providing admin/user services, typed image access, and consolidated tracing.
- Secure + unsecure configuration parsing through `SecureConfigHelper` for environment-specific secrets.
- Heavy use of `EntityExtensions` for safe get/set operations and effective value resolution between Target and PreImage.
- ExecuteMultiple batching for audit-log inserts and product line recalculations to maintain transactional efficiency.
- HttpClient resilience with exponential backoff, telemetry breadcrumbs, and integration logging for external ERP synchronization.
- FakeXrmEasy.9 unit tests proving rules remain intact, enabling regression-free refactors and continuous delivery confidence.
- OptionSet and Money handling patterns guaranteeing numeric stability across locales and currencies.
- SetState message interception ensuring SLA rules remain valid even when records transition via workflow automation.
- Application Insights-ready tracing strings embedded in every plugin for operational monitoring.

## 🔍 Per-Solution Deep Dive
### 1. Account Governance Plugin
- **Purpose:** Enforce segmentation, credit approvals, and duplicate prevention for account records regardless of data source.
- **Key files:** `solution-1-account-governance-plugin/AccountGovernancePlugin.cs`, `shared/EntityExtensions.cs`.
- **Techniques:** OptionSet classification, revenue delta guarding, territory lookups, duplication checks using FetchXML.
```csharp
            if (decreasePct > MAX_REVENUE_DECREASE_PCT)
            {
                context.Trace("Revenue decrease blocked: {0:P0} (old: {1:C}, new: {2:C})",
                    decreasePct, oldRevenue, newRevenue);

                context.Block(
                    $"Annual Revenue cannot be reduced by more than 50% in a single update. " +
                    $"Previous value: {oldRevenue:C}. Attempted value: {newRevenue:C}. " +
                    $"If this is intentional, please contact your Finance Administrator."
                );
            }
```
- **Executive takeaway:** Guarantees account governance policies are enforced even when integrations bypass UI scripts.

### 2. Opportunity Revenue Plugin
- **Purpose:** Maintain opportunity revenue integrity, forecast accuracy, and win validations in the pipeline.
- **Key files:** `solution-2-opportunity-revenue-plugin/OpportunityRevenuePlugin.cs`, `shared/Constants.cs`.
- **Techniques:** Pre-image effective value comparisons, forecast category automation, stale opportunity detection, Win message guardrails.
```csharp
            var weightedRevenue = estimatedValue * (probability / 100m);
            var rounded         = Math.Round(weightedRevenue, 2);
            var currentWeighted = target.GetEffective(preImage,
                OpportunityFields.WeightedRevenue, 0m);
            if (currentWeighted != rounded)
            {
                target[OpportunityFields.WeightedRevenue] = new Money(rounded);
                context.Trace("Weighted Revenue calculated: {0:C} ({1:C} × {2}%)",
                    rounded, estimatedValue, probability);
            }
```
- **Executive takeaway:** Produces consistent pipeline analytics for finance leadership and avoids manual forecast remediation.

### 3. Case SLA Engine
- **Purpose:** Enforce SLA deadlines, escalation tiers, and resolution checks for high-volume customer service operations.
- **Key files:** `solution-3-case-sla-plugin/CaseSlaPlugin.cs`, `solution-3-case-sla-plugin/CaseEscalationPlugin.cs`.
- **Techniques:** Priority matrices, account tier lookups, SLA breach detection, SetState handling for reopen scenarios.
```csharp
            if (context.IsSetState)
            {
                HandleStateChange(context, target, preImage);
                return;
            }
            EnforcePriorityMatrix(context, target, preImage);
            CalculateSlaDeadline(context, target, preImage);
            CheckSlaBreachStatus(context, target, preImage);
```
- **Executive takeaway:** Keeps customer support SLAs compliant even when cases arrive via email-to-case or bulk imports.

### 4. Audit Log Plugin
- **Purpose:** Deliver configurable, immutable field-level audits across entities with zero custom code per entity.
- **Key files:** `solution-4-audit-log-plugin/AuditLogPlugin.cs`, `solution-4-audit-log-plugin/AuditLogPlugin.config.cs`.
- **Techniques:** Secure config parsing, ExecuteMultiple batching, selective field change detection, depth overrides for chain execution.
```csharp
                var auditRecord = BuildAuditRecord(
                    context, entityName, fieldTrimmed, oldValue, newValue);

                auditRecords.Add(auditRecord);
                if (auditRecords.Count >= maxBatch)
                {
                    context.Trace("Max batch size ({0}) reached — stopping field scan.", maxBatch);
                    break;
                }
```
- **Executive takeaway:** Creates auditable trails for regulated industries without relying solely on platform auditing toggle switches.

### 5. External Integration Plugin
- **Purpose:** Synchronize Dataverse transactions with ERP systems using resilient HTTP pipelines and structured logging.
- **Key files:** `solution-5-external-integration-plugin/ExternalIntegrationPlugin.cs`, `solution-5-external-integration-plugin/IntegrationPayloadBuilder.cs`.
- **Techniques:** HttpClient retry orchestration, secure config secrets, payload serialization with metadata envelope, integration logging entity.
```csharp
                    if (response.IsSuccessStatusCode)
                        return (true, lastBody, lastStatus);
                    if (lastStatus == 429 || lastStatus >= 500)
                    {
                        if (attempt < maxRetries)
                        {
                            var delay = (int)Math.Pow(2, attempt - 1) * 1000; // 1s, 2s, 4s
                            context.Trace("Retryable error {0}. Waiting {1}ms before retry.",
                                lastStatus, delay);
                            await Task.Delay(delay);
                            continue;
                        }
                    }
```
- **Executive takeaway:** Provides CIOs confidence that customer and revenue data lands in ERP reliably with observable telemetry for every transaction.

## 🤝 About Halyse Technologies
Halyse Technologies is a Microsoft Power Platform center of excellence delivering governed Dataverse solutions for regulated enterprises. Led by Mohammed Anees (friendanees3@gmail.com), we specialize in ALM, telemetry, and enterprise-scale Dynamics 365 implementations that resonate with IT Directors, CTOs, and CIOs across global organizations.

## 🛡️ License
Licensed under the MIT License. Review the `LICENSE` file for permitted use, attribution requirements, and warranty disclaimers.
