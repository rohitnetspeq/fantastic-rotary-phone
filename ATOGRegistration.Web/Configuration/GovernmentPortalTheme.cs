namespace ATOGRegistration.Web.Configuration
{
    /// <summary>
    /// Centralised presentation and service configuration for the Sikkim G2C Web Applications.
    /// Values are bound from the "GovernmentPortal" section of appsettings.json.
    /// Provides standardised GIGW 3.0 configuration, department identity, and 10 pre-configured
    /// departmental themes (see gigw-template.css) for 30 Government of Sikkim citizen-centric services.
    /// </summary>
    public class GovernmentPortalTheme
    {
        public const string SectionName = "GovernmentPortal";

        // ----- Identity & Department --------------------------------------------

        public string GovernmentName { get; set; } = "Government of Sikkim";
        public string GovernmentNameNepali { get; set; } = "??????? ?????";
        public string DepartmentName { get; set; } = "Tourism & Civil Aviation Department";
        public string ServiceName { get; set; } = "Registration & Renewal of Travel Agency / Tour Operator";
        public string HelplinePhone { get; set; } = "03592-209090 / 1800-345-3256";
        public string OfficialEmail { get; set; } = "secy-tourism@sikkim.gov.in";
        public string OfficeAddress { get; set; } = "Paryatan Bhawan, Tadong, Gangtok, Sikkim - 737102";
        public string WebInformationManager { get; set; } = "Joint Secretary (IT & Citizen Services), Tourism & Civil Aviation Department";

        // ----- Assets -----------------------------------------------------------

        public string LogoLightPath { get; set; } = "~/images/sikkim-government-logo-light.webp";
        public string LogoDarkPath { get; set; } = "~/images/sikkim-government-logo-dark.webp";
        public string HeroIllustrationPath { get; set; } = "~/images/mountains-banner.webp";
        public string EligibilityImagePath { get; set; } = "~/images/service-eligibility.svg";
        public string DocumentsImagePath { get; set; } = "~/images/service-documents.svg";
        public string FeesImagePath { get; set; } = "~/images/service-fees.svg";

        // ----- Theme selection --------------------------------------------------

        /// <summary>
        /// The department's active theme name. Must exist in <see cref="Themes"/>.
        /// Default: "Alpine Blue".
        /// </summary>
        public string DefaultTheme { get; set; } = "Alpine Blue";

        // ----- External integration --------------------------------------------

        /// <summary>
        /// Sikkim GO single sign-on / Citizen Portal authentication endpoint.
        /// </summary>
        public string SikkimGoLoginUrl { get; set; } = "https://sso.netspeq.com/";

        // ----- Language ---------------------------------------------------------

        public string DefaultLanguage { get; set; } = "en";
        public string[] SupportedLanguages { get; set; } = new[] { "en", "ne", "hi" };

        // ----- Service-specific notifications & resources ---------------------

        public string ServiceId { get; set; } = "tourism-travel-agent-service";
        public bool ShowExpiredResources { get; set; } = false;
        public List<ServiceResourceItem> ServiceResources { get; set; } = new();

        // ----- Department administrator workflow ------------------------------

        /// <summary>
        /// Workflow, counters, queue categories and activity types that drive the Department
        /// Administrator dashboard. Bound from "GovernmentPortal:DepartmentWorkflow".
        /// </summary>
        public DepartmentWorkflowConfig DepartmentWorkflow { get; set; } = new();

        // ----- Service-specific citizen quick access actions ------------------

        public List<CitizenQuickAction> CitizenQuickActions { get; set; } = new()
        {
            new CitizenQuickAction
            {
                Id = "new-application",
                Title = "New Application",
                Description = "Apply for fresh licence",
                Icon = "fas fa-file-signature",
                DisplayOrder = 1,
                IsEnabled = true,
                Instructions = new List<string>
                {
                    "Review the eligibility conditions and required documents before starting.",
                    "Keep scanned copies of all mandatory documents ready in PDF format.",
                    "Sign in through Sikkim GO and select New Application for Travel Agent / Tour Operator service.",
                    "Fill the form, upload documents, and submit the application."
                },
                Prerequisites = new List<string>
                {
                    "Valid COI/RC or equivalent proof as per department checklist",
                    "Trade license / firm registration details",
                    "Scanned documents in accepted format and size"
                },
                NextActionLabel = "Continue with Sikkim GO",
                NextActionType = QuickActionNextActionType.SikkimGO
            },
            new CitizenQuickAction
            {
                Id = "renewal",
                Title = "Renewal",
                Description = "Renew existing certificate",
                Icon = "fas fa-sync-alt",
                DisplayOrder = 2,
                IsEnabled = true,
                Instructions = new List<string>
                {
                    "Keep your previous registration/certificate details ready.",
                    "Verify renewal eligibility and any updated compliance requirements.",
                    "Sign in through Sikkim GO and open the Renewal workflow.",
                    "Complete the renewal form and submit updated documents."
                },
                Prerequisites = new List<string>
                {
                    "Existing registration reference number",
                    "Updated supporting documents"
                },
                NextActionLabel = "Continue with Sikkim GO",
                NextActionType = QuickActionNextActionType.SikkimGO
            },
            new CitizenQuickAction
            {
                Id = "download-certificate",
                Title = "Download Certificate",
                Description = "Access issued certificate",
                Icon = "fas fa-certificate",
                DisplayOrder = 3,
                IsEnabled = true,
                Instructions = new List<string>
                {
                    "Ensure your application has been approved by the department.",
                    "Keep your application reference and registered mobile/email ready.",
                    "Sign in and open your approved application record.",
                    "Download the certificate and save a copy for future reference."
                },
                NextActionLabel = "Continue with Sikkim GO",
                NextActionType = QuickActionNextActionType.SikkimGO
            },
            new CitizenQuickAction
            {
                Id = "download-admit-card",
                Title = "Download Admit Card",
                Description = "Open admit card instructions",
                Icon = "fas fa-id-card",
                DisplayOrder = 4,
                IsEnabled = true,
                Instructions = new List<string>
                {
                    "Confirm the relevant examination/recruitment notification details.",
                    "Keep your registration number and date of birth/login credentials ready.",
                    "Use the official admit card portal configured for this service.",
                    "Download and print the admit card for verification at the venue."
                },
                NextActionLabel = "Download Admit Card",
                NextActionType = QuickActionNextActionType.ExternalUrl,
                TargetUrl = "#downloads-resources"
            },
            new CitizenQuickAction
            {
                Id = "view-results",
                Title = "View Results",
                Description = "Check published results",
                Icon = "fas fa-poll",
                DisplayOrder = 5,
                IsEnabled = true,
                Instructions = new List<string>
                {
                    "Open the official result destination configured for this service.",
                    "Enter the required credentials such as registration or roll number.",
                    "Verify your details carefully before downloading result documents."
                },
                NextActionLabel = "View Results",
                NextActionType = QuickActionNextActionType.ExternalUrl,
                TargetUrl = "#downloads-resources"
            },
            new CitizenQuickAction
            {
                Id = "prepare-documents",
                Title = "Prepare Documents",
                Description = "Required paperwork checklist",
                Icon = "fas fa-list-check",
                DisplayOrder = 6,
                IsEnabled = true,
                Instructions = new List<string>
                {
                    "Review the official document checklist for this service.",
                    "Ensure all files are self-attested where required.",
                    "Use accepted file type and size limits mentioned in service guidelines.",
                    "Keep files clearly named for easy upload during application."
                },
                Prerequisites = new List<string>
                {
                    "PDF/JPG files as per the service checklist",
                    "File size limits as published by the department"
                },
                NextActionLabel = "Review Checklist",
                NextActionType = QuickActionNextActionType.ExternalUrl,
                TargetUrl = "#eligibility-criteria"
            },
            new CitizenQuickAction
            {
                Id = "contact-support",
                Title = "Contact Support",
                Description = "Get help and raise grievance",
                Icon = "fas fa-comment-dots",
                DisplayOrder = 7,
                IsEnabled = true,
                Instructions = new List<string>
                {
                    "Use helpline channels for service clarifications.",
                    "Keep your application reference handy before raising a query.",
                    "Use the official grievance portal for unresolved issues."
                },
                NextActionLabel = "Open Support Portal",
                NextActionType = QuickActionNextActionType.ExternalUrl,
                TargetUrl = "https://samadhan.sikkim.gov.in"
            }
        };

        // ----- 10 Departmental Themes Catalogue (hex values mirror gigw-template.css) -----

        public IDictionary<string, ThemeDefinition> Themes { get; set; } = new Dictionary<string, ThemeDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["Alpine Blue"] = new ThemeDefinition
            {
                Name = "Alpine Blue",
                Slug = "alpine-blue",
                PrimaryHex = "#123B6D",
                AccentHex = "#0B65C2",
                Description = "Kanchenjunga Azure & Slate Navy. Recommended for Tourism, Civil Aviation, Transport, IT & Communications (DITEC).",
                RecommendedDepartments = "Tourism & Civil Aviation, Transport Department, DITEC, Skill Development",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Emerald Green"] = new ThemeDefinition
            {
                Name = "Emerald Green",
                Slug = "emerald-green",
                PrimaryHex = "#0D4F3C",
                AccentHex = "#0B7A55",
                Description = "Lush Sikkim Pine & Herbal Green. Recommended for Agriculture, Horticulture, Organic Mission, Forest & Environment.",
                RecommendedDepartments = "Agriculture & Horticulture, Forest & Environment, Sikkim Organic Mission, Animal Husbandry",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Himalayan Dusk"] = new ThemeDefinition
            {
                Name = "Himalayan Dusk",
                Slug = "himalayan-dusk",
                PrimaryHex = "#152935",
                AccentHex = "#2B6A88",
                Description = "Twilight Slate & Glacier Blue on a warm cream surface. Recommended for Health & Family Welfare, Disaster Management, Police & Fire Services.",
                RecommendedDepartments = "Health & Family Welfare, Sikkim State Disaster Management Authority (SSDMA), Police & Fire Services",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Dusk Mauve"] = new ThemeDefinition
            {
                Name = "Dusk Mauve",
                Slug = "dusk-mauve",
                PrimaryHex = "#22223B",
                AccentHex = "#8B4A62",
                Description = "Midnight Indigo & Dusty Mauve. Recommended for Ecclesiastical Affairs, Culture & Heritage, Handlooms & Handicrafts.",
                RecommendedDepartments = "Ecclesiastical Affairs, Cultural Affairs & Heritage, Directorate of Handicrafts & Handloom",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Royal Indigo"] = new ThemeDefinition
            {
                Name = "Royal Indigo",
                Slug = "royal-indigo",
                PrimaryHex = "#2A2F73",
                AccentHex = "#4338CA",
                Description = "Sovereign Secretariat Indigo & Periwinkle. Recommended for Finance, Revenue & Commercial Taxes, Excise, Law & Parliamentary Affairs.",
                RecommendedDepartments = "Finance Department, Commercial Taxes & Excise, Law & Parliamentary Affairs",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Mountain Slate"] = new ThemeDefinition
            {
                Name = "Mountain Slate",
                Slug = "mountain-slate",
                PrimaryHex = "#22333F",
                AccentHex = "#2D6A8A",
                Description = "Himalayan Granite & Slate. Recommended for Roads & Bridges, Building & Housing, Urban Development, Mines & Geology.",
                RecommendedDepartments = "Roads & Bridges Department, Buildings & Housing, Urban Development (UDD), Mines & Geology",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Cardamom Teal"] = new ThemeDefinition
            {
                Name = "Cardamom Teal",
                Slug = "cardamom-teal",
                PrimaryHex = "#0A4A47",
                AccentHex = "#0B7C80",
                Description = "Teesta River Glacier Teal. Recommended for Commerce & Industries, Water Resources, Energy & Power, Fisheries.",
                RecommendedDepartments = "Commerce & Industries (MSME), Water Resources & River Development, Power Department, Fisheries",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Sandstone Slate"] = new ThemeDefinition
            {
                Name = "Sandstone Slate",
                Slug = "sandstone-slate",
                PrimaryHex = "#2F3A40",
                AccentHex = "#9A4F3C",
                Description = "Charcoal Slate & Terracotta on a warm sandstone surface. Recommended for Social Welfare, Women & Child Development, Rural Development.",
                RecommendedDepartments = "Social Welfare Department, Women & Child Development, Rural Development Department (RDD), Education",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Sage Peach"] = new ThemeDefinition
            {
                Name = "Sage Peach",
                Slug = "sage-peach",
                PrimaryHex = "#203A3C",
                AccentHex = "#B0562A",
                Description = "Deep Sage & Burnt Peach. Approachable yet official feel for citizen-facing services.",
                RecommendedDepartments = "Education, Social Justice, Municipal & Civic Services, Urban Local Bodies",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Capitol Blue"] = new ThemeDefinition
            {
                Name = "Capitol Blue",
                Slug = "capitol-blue",
                PrimaryHex = "#002147",
                AccentHex = "#C62828",
                Description = "Traditional Federal Light (USWDS Standard). Traditional Navy Blue & Safety Red. Highest trust & accountability.",
                RecommendedDepartments = "Federal & State Assembly, Judiciary, General Administration, Official Gazette",
                UtilityBarClass = "gov-top-bar",
                HeaderClass = "gov-header",
                NavbarClass = "gov-navbar",
                HeroClass = "gov-hero-section",
                PrimaryButtonClass = "btn-gov-accent",
                SecondaryButtonClass = "btn-outline-gov-light",
                FooterClass = "gov-footer"
            },
            ["Royal Navy"] = new ThemeDefinition
            {
                Name = "Royal Navy",
                Slug = "royal-navy",
                PrimaryHex = "#173A59",
                AccentHex = "#2C608B",
                Description = "Deep navy, blue and warm gold for public services.",
                RecommendedDepartments = "Tourism, public service portals"
            }
        };

        // ----- Resolved helpers -------------------------------------------------

        public ThemeDefinition GetTheme(string? requestedTheme = null)
        {
            var key = (string.IsNullOrWhiteSpace(requestedTheme) ? DefaultTheme : requestedTheme)?.Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                return Themes["Alpine Blue"];
            }

            // 1. Direct dictionary match
            if (Themes.TryGetValue(key, out var directTheme))
            {
                return directTheme;
            }

            // 2. Case-insensitive name match
            var nameMatch = Themes.FirstOrDefault(kvp => string.Equals(kvp.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
            if (nameMatch != null)
            {
                return nameMatch;
            }

            // 3. Match by Slug (e.g., "himalayan-dusk", "sage-peach", "capitol-blue")
            var slugMatch = Themes.Values.FirstOrDefault(t => string.Equals(t.Slug, key, StringComparison.OrdinalIgnoreCase));
            if (slugMatch != null)
            {
                return slugMatch;
            }

            // 4. Match by Alias or partial keyword (e.g. "Soft Rust Copper", "Cyber", "Capitol", etc.)
            var aliasMatch = Themes.Values.FirstOrDefault(t =>
                key.Contains(t.Slug, StringComparison.OrdinalIgnoreCase) ||
                key.Contains(t.Name, StringComparison.OrdinalIgnoreCase) ||
                t.Name.Contains(key, StringComparison.OrdinalIgnoreCase) ||
                t.Description.Contains(key, StringComparison.OrdinalIgnoreCase) ||
                (key.Contains("Dusk", StringComparison.OrdinalIgnoreCase) && t.Slug == "himalayan-dusk") ||
                (key.Contains("Mauve", StringComparison.OrdinalIgnoreCase) && t.Slug == "dusk-mauve") ||
                (key.Contains("Sandstone", StringComparison.OrdinalIgnoreCase) && t.Slug == "sandstone-slate") ||
                (key.Contains("Peach", StringComparison.OrdinalIgnoreCase) && t.Slug == "sage-peach") ||
                (key.Contains("Capitol", StringComparison.OrdinalIgnoreCase) && t.Slug == "capitol-blue") ||
                (key.Contains("Green", StringComparison.OrdinalIgnoreCase) && t.Slug == "emerald-green") ||
                (key.Contains("Blue", StringComparison.OrdinalIgnoreCase) && t.Slug == "alpine-blue") ||
                (key.Contains("Indigo", StringComparison.OrdinalIgnoreCase) && t.Slug == "royal-indigo") ||
                (key.Contains("Slate", StringComparison.OrdinalIgnoreCase) && t.Slug == "mountain-slate") ||
                (key.Contains("Teal", StringComparison.OrdinalIgnoreCase) && t.Slug == "cardamom-teal")
            );
            if (aliasMatch != null)
            {
                return aliasMatch;
            }

            // 5. Fallback to DefaultTheme if resolvable, otherwise Alpine Blue
            return Themes.TryGetValue(DefaultTheme, out var fallback) ? fallback : Themes["Alpine Blue"];
        }

        public string GetThemeSlug(string? requestedTheme = null)
        {
            return GetTheme(requestedTheme).Slug;
        }

        public bool IsSupportedTheme(string? themeName)
            => !string.IsNullOrWhiteSpace(themeName) && GetTheme(themeName) != null;
    }

    /// <summary>
    /// Definition of a single government theme.
    /// </summary>
    public class ThemeDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string Slug { get; set; } = string.Empty;
        public string PrimaryHex { get; set; } = "#003366";
        public string AccentHex { get; set; } = "#0077c8";
        public string Description { get; set; } = string.Empty;
        public string RecommendedDepartments { get; set; } = string.Empty;

        public string UtilityBarClass { get; set; } = "gov-top-bar";
        public string HeaderClass { get; set; } = "gov-header";
        public string NavbarClass { get; set; } = "gov-navbar";
        public string HeroClass { get; set; } = "gov-hero-section";
        public string PrimaryButtonClass { get; set; } = "btn-gov-accent";
        public string SecondaryButtonClass { get; set; } = "btn-outline-gov-light";
        public string FooterClass { get; set; } = "gov-footer";
    }

    public enum QuickActionNextActionType
    {
        None = 0,
        SikkimGO = 1,
        ExternalUrl = 2,
        DocumentDownload = 3
    }

    /// <summary>Where an application currently sits relative to the logged-in administrator.</summary>
    public enum WorkflowStage
    {
        AtDesk = 1,
        WithOtherAuthority = 2,
        Closed = 3
    }

    public class DepartmentWorkflowConfig
    {
        public string Designation { get; set; } = string.Empty;
        public string AdministrativeLevel { get; set; } = string.Empty;

        /// <summary>Permission keys held by the logged-in administrator; compared with <see cref="WorkflowActionConfig.Permission"/>.</summary>
        public List<string> Permissions { get; set; } = new();

        public int QueueMaxItems { get; set; } = 8;
        public int MaxCounters { get; set; } = 6;

        /// <summary>Share of a status's configured SLA after which an application is flagged as approaching its deadline.</summary>
        public int ApproachingDeadlinePercent { get; set; } = 75;

        public List<WorkflowStatusConfig> Statuses { get; set; } = new();
        public List<QueueCategoryConfig> QueueCategories { get; set; } = new();
        public List<WorkflowActionConfig> Actions { get; set; } = new();
        public List<WorkflowCounterConfig> Counters { get; set; } = new();
        public List<ActivityTypeConfig> ActivityTypes { get; set; } = new();
        public List<RegisterFilterConfig> RegisterFilters { get; set; } = new();
    }

    public class WorkflowStatusConfig
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public WorkflowStage Stage { get; set; } = WorkflowStage.AtDesk;

        /// <summary>Visual style of the status pill: success, warning, info, secondary or danger.</summary>
        public string StatusStyle { get; set; } = "secondary";

        /// <summary>Action-queue category the status belongs to (only used while Stage is AtDesk).</summary>
        public string? CategoryKey { get; set; }

        /// <summary>Expected processing time in days at this stage. Leave empty when no service-level timeline is defined.</summary>
        public int? SlaDays { get; set; }

        /// <summary>Higher values are listed first among applications with the same urgency.</summary>
        public int PriorityWeight { get; set; }
    }

    public class QueueCategoryConfig
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public class WorkflowActionConfig
    {
        public string StatusKey { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Icon { get; set; } = "fas fa-arrow-right";

        /// <summary>Permission required to perform the action; empty means no specific permission is needed.</summary>
        public string? Permission { get; set; }

        /// <summary>Outcomes the administrator can choose when performing the action in the workspace. Empty shows a single confirm button.</summary>
        public List<WorkflowOutcomeConfig> Outcomes { get; set; } = new();
    }

    public class WorkflowOutcomeConfig
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool RequiresRemarks { get; set; }
    }

    public class WorkflowCounterConfig
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Icon { get; set; } = "fas fa-circle";
        public WorkflowStage Stage { get; set; } = WorkflowStage.AtDesk;

        /// <summary>Statuses counted. Empty counts every status in <see cref="Stage"/>.</summary>
        public List<string> StatusKeys { get; set; } = new();
        public int DisplayOrder { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public class ActivityTypeConfig
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public class RegisterFilterConfig
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public List<string> ActivityKeys { get; set; } = new();
        public int DisplayOrder { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public class CitizenQuickAction
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Icon { get; set; } = "fas fa-circle";
        public int DisplayOrder { get; set; }
        public bool IsEnabled { get; set; } = true;
        public List<string> Instructions { get; set; } = new();
        public string NextActionLabel { get; set; } = string.Empty;
        public QuickActionNextActionType NextActionType { get; set; } = QuickActionNextActionType.None;
        public string? TargetUrl { get; set; }
        public List<string> Prerequisites { get; set; } = new();
    }

    public enum ServiceResourceCategory
    {
        OfficialNotifications = 1,
        UserManualsAndGuidelines = 2,
        ActsRulesAndGovernmentOrders = 3,
        FormsAndReferenceDocuments = 4,
        OtherOfficialResources = 5
    }

    public class ServiceResourceItem
    {
        public string Id { get; set; } = string.Empty;
        public string ServiceId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public ServiceResourceCategory Category { get; set; }
        public DateTime? PublicationDate { get; set; }
        public DateTime? EffectiveDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public string? FileUrl { get; set; }
        public string? ExternalUrl { get; set; }
        public string FileType { get; set; } = string.Empty;
        public string FileSize { get; set; } = string.Empty;
        public string Language { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool IsEnabled { get; set; } = true;
        public bool IsImportant { get; set; } = false;
    }
}
