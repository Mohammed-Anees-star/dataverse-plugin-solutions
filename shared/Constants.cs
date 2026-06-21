// ============================================================================
// SHARED: Constants.cs — Entity, Field, and Option Set Constants
// ============================================================================
// PURPOSE:
// Centralizes all string literals for entity names, field names, and option
// set values. Eliminates magic strings throughout plugin code.
//
// CRITICAL RULE: Never use raw strings like "new_revenue" in plugin code.
//               Always reference a constant from this file.
//               This prevents typos that are impossible to catch at compile time.
// ============================================================================

namespace Halyse.Dataverse.Plugins.Shared
{
    /// <summary>Dataverse entity logical names.</summary>
    public static class Entities
    {
        public const string Account       = "account";
        public const string Contact       = "contact";
        public const string Opportunity   = "opportunity";
        public const string Case          = "incident";
        public const string Lead          = "lead";
        public const string Quote         = "quote";
        public const string Order         = "salesorder";
        public const string Invoice       = "invoice";
        public const string Task          = "task";
        public const string Annotation    = "annotation";
        public const string SystemUser    = "systemuser";
        public const string Team          = "team";
        public const string Territory     = "territory";
        public const string Queue         = "queue";
        public const string QueueItem     = "queueitem";

        // Custom entities (replace new_ with your publisher prefix)
        public const string AuditLog           = "new_auditlog";
        public const string CaseEscalation     = "new_caseescalation";
        public const string IntegrationLog     = "new_integrationlog";
        public const string SystemConfig       = "new_systemconfig";
    }

    /// <summary>Plugin message names used in stage registration.</summary>
    public static class Messages
    {
        public const string Create   = "Create";
        public const string Update   = "Update";
        public const string Delete   = "Delete";
        public const string Assign   = "Assign";
        public const string SetState = "SetStateDynamicEntity";
        public const string Retrieve = "Retrieve";
        public const string RetrieveMultiple = "RetrieveMultiple";
        public const string Associate  = "Associate";
        public const string Disassociate = "Disassociate";
        public const string Win        = "Win";
        public const string Lose       = "Lose";
        public const string Close      = "CloseIncident";
    }

    /// <summary>Plugin execution stage values.</summary>
    public static class Stages
    {
        public const int PreValidation  = 10;
        public const int PreOperation   = 20;
        public const int PostOperation  = 40;
    }

    /// <summary>Account entity field names.</summary>
    public static class AccountFields
    {
        public const string AccountId          = "accountid";
        public const string Name               = "name";
        public const string Revenue            = "revenue";
        public const string NumberOfEmployees  = "numberofemployees";
        public const string Website            = "websiteurl";
        public const string Email              = "emailaddress1";
        public const string Phone              = "telephone1";
        public const string Country            = "address1_country";
        public const string ParentAccountId    = "parentaccountid";
        public const string OwnerId            = "ownerid";
        public const string StateCode          = "statecode";
        public const string StatusCode         = "statuscode";
        public const string Industry           = "industrycode";
        public const string CustomerTypeCode   = "customertypecode";
        public const string CreditLimit        = "creditlimit";
        public const string CreditOnHold       = "creditonhold";
        public const string Territory          = "new_territory";

        // Custom fields
        public const string Segment            = "new_segment";
        public const string WeightedRevenue    = "new_weightedrevenue";
        public const string TerritoryRegion    = "new_territoryregion";
        public const string RequiresCreditApproval = "new_requirescreditapproval";
        public const string LastGovernanceCheck    = "new_lastgovernancecheck";
    }

    /// <summary>Opportunity entity field names.</summary>
    public static class OpportunityFields
    {
        public const string OpportunityId       = "opportunityid";
        public const string Name                = "name";
        public const string EstimatedValue      = "estimatedvalue";
        public const string ActualValue         = "actualvalue";
        public const string CloseDate           = "estimatedclosedate";
        public const string ActualCloseDate     = "actualclosedate";
        public const string Probability         = "closeprobability";
        public const string CustomerId          = "customerid";
        public const string OwnerId             = "ownerid";
        public const string StateCode           = "statecode";
        public const string StatusCode          = "statuscode";
        public const string StepName            = "stepname";
        public const string Description         = "description";

        // Custom fields
        public const string WeightedRevenue     = "new_weightedrevenue";
        public const string ForecastCategory    = "new_forecastcategory";
        public const string CompetitorRisk      = "new_competitorrisk";
        public const string WinProbabilityScore = "new_winprobabilityscore";
        public const string LastIntelligenceRun = "new_lastintelligencerun";
    }

    /// <summary>Case (Incident) entity field names.</summary>
    public static class CaseFields
    {
        public const string CaseId           = "incidentid";
        public const string Title            = "title";
        public const string Description      = "description";
        public const string CustomerId       = "customerid";
        public const string OwnerId          = "ownerid";
        public const string PriorityCode     = "prioritycode";
        public const string StateCode        = "statecode";
        public const string StatusCode       = "statuscode";
        public const string CaseTypeCode     = "casetypecode";
        public const string CreatedOn        = "createdon";
        public const string ModifiedOn       = "modifiedon";
        public const string ResolvedOn       = "resolvedon";

        // Custom fields
        public const string SlaDeadline      = "new_sladeadline";
        public const string SlaBreached      = "new_slabreached";
        public const string EscalationTier   = "new_escalationtier";
        public const string SeverityCode     = "new_severitycode";
        public const string ResolutionSummary= "new_resolutionsummary";
        public const string RootCause        = "new_rootcause";
        public const string NegativeSentiment= "new_negativesentiment";
        public const string AccountTier      = "new_accounttier";
    }

    /// <summary>Option set values for common fields.</summary>
    public static class OptionSets
    {
        public static class StateCode
        {
            public const int Active   = 0;
            public const int Inactive = 1;
            public const int Resolved = 1; // For incidents
            public const int Won      = 1; // For opportunities
            public const int Lost     = 2; // For opportunities
        }

        public static class Priority
        {
            public const int Critical = 1;
            public const int High     = 2;
            public const int Normal   = 3;
            public const int Low      = 4;
        }

        public static class Segment
        {
            public const int SMB        = 1;
            public const int MidMarket  = 2;
            public const int Enterprise = 3;
        }

        public static class EscalationTier
        {
            public const int Tier1     = 1;
            public const int Tier2     = 2;
            public const int Tier3     = 3;
            public const int Executive = 4;
        }

        public static class ForecastCategory
        {
            public const int Pipeline  = 1;
            public const int BestCase  = 2;
            public const int Commit    = 3;
            public const int Omitted   = 4;
            public const int Closed    = 5;
        }
    }

    /// <summary>SLA response time hours by priority code.</summary>
    public static class SlaHours
    {
        public const double Critical = 2.0;
        public const double High     = 8.0;
        public const double Normal   = 24.0;
        public const double Low      = 72.0;

        public static double GetHours(int priorityCode)
        {
            return priorityCode switch
            {
                OptionSets.Priority.Critical => Critical,
                OptionSets.Priority.High     => High,
                OptionSets.Priority.Normal   => Normal,
                OptionSets.Priority.Low      => Low,
                _                            => Normal
            };
        }
    }
}
