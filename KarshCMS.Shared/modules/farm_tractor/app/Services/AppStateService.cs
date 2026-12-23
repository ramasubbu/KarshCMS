using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FarmTractor.Shared.Models;
using KarshCMS.Core.Products;

namespace FarmTractor.Shared.Services
{
    public class AppStateService
    {
        private readonly DatabaseService _dbService;

        public event Action? OnStateChanged;

        public UserProfile User { get; set; } = new();
        public AppConfig SystemSettings { get; set; } = new();
        public bool IsAuthenticated { get; set; } = false;
        public bool IsAdmin => _account.Admin;
        public List<UserProfile> Users { get; set; } = new();

        public List<LandParcel> Parcels { get; set; } = new();
        public LandParcel? ActiveParcel => Parcels.FirstOrDefault(p => p.Id == User.ActiveParcelId) ?? Parcels.FirstOrDefault();

        public List<TractorItem> Tractors { get; set; } = new();
        public List<RentalBooking> Bookings { get; set; } = new();
        public WeatherInfo Weather { get; set; } = new();
        public List<CropAdvisoryItem> Advisories { get; set; } = new();
        public List<MandiPriceItem> MandiPrices { get; set; } = new();
        public List<FarmTaskItem> Tasks { get; set; } = new();
        public List<AgriNewsItem> AgriNews { get; set; } = new();
        public List<HelplineItem> Helplines { get; set; } = new();

        // New Feature Data
        public List<DiseaseDetectionResult> DiseaseLibrary { get; set; } = new();
        public SoilHealthData SoilHealth { get; set; } = new();
        public List<SoilTestLab> SoilTestLabs { get; set; } = new();
        public List<GovernmentScheme> GovernmentSchemes { get; set; } = new();
        public List<LoanProduct> LoanProducts { get; set; } = new();
        public List<InsuranceCropInfo> InsuranceCrops { get; set; } = new();
        public List<SprayScheduleItem> SpraySchedule { get; set; } = new();
        public List<FarmExpenseItem> FarmExpenses { get; set; } = new();

        public int OnboardingStep { get; set; } = 1;
        public bool IsDarkMode { get; set; } = false;
        public bool IsDbConnected => _dbService.IsConnected;
        public string DbLastError => _dbService.LastError;

        private readonly ProductAccount _account;
        private readonly CatalogStore _people;
        private static readonly CatalogList People = new("users", []);
        public string Logo => SystemSettings.AppLogoUrl is null or "" or "karshfarm_logo.svg" ? "_content/FarmTractor.Shared/karshfarm_logo.svg" : SystemSettings.AppLogoUrl;

        public AppStateService(DatabaseService dbService, ProductAccount account, CatalogStore people)
        {
            _dbService = dbService; _account = account; _people = people;
            InitializeDefaultData();
        }

        public async Task LoadInitialDataAsync()
        {
            await _dbService.InitializeAsync();

            Users = await _dbService.GetUsersAsync();
            await SignInAsync();

            Parcels = await _dbService.GetParcelsAsync(User.Id);
            Tasks = await _dbService.GetTasksAsync(User.Id);

            var dbTractors = await _dbService.GetTractorsAsync();
            if (dbTractors.Any())
            {
                Tractors = dbTractors;
            }

            var dbBookings = await _dbService.GetUserBookingsAsync(User.Id);
            if (dbBookings.Any())
            {
                Bookings = dbBookings;
            }

            var dbMandi = await _dbService.GetMandiPricesAsync();
            if (dbMandi.Any())
            {
                MandiPrices = dbMandi;
            }

            var dbAdv = await _dbService.GetCropAdvisoriesAsync();
            if (dbAdv.Any())
            {
                Advisories = dbAdv;
            }

            var dbSchemes = await _dbService.GetGovernmentSchemesAsync();
            if (dbSchemes.Any())
            {
                GovernmentSchemes = dbSchemes;
            }

            var dbDiseases = await _dbService.GetDiseaseLibraryAsync();
            if (dbDiseases.Any())
            {
                DiseaseLibrary = dbDiseases;
            }

            FarmExpenses = await _dbService.GetFarmExpensesAsync(User.Id);

            var dbSettings = await _dbService.GetAppSettingsAsync();
            if (dbSettings != null)
            {
                SystemSettings = dbSettings;
            }

            NotifyStateChanged();
        }

        private void InitializeDefaultData()
        {
            // Do not auto-authenticate on startup. Default to no user signed in.
            User = new UserProfile();
            IsAuthenticated = false;

            Weather = new WeatherInfo
            {
                Location = "Mandla, MP",
                TemperatureC = 28,
                HighTempC = 32,
                LowTempC = 21,
                Condition = "Partly Cloudy",
                RainProbabilityPercent = 15,
                HumidityPercent = 60,
                WindSpeedKmH = 14,
                SprayAdvisory = "Ideal spray conditions today between 2:00 PM and 6:00 PM.",
                Forecast = new List<DailyForecast>
                {
                    new DailyForecast { DayName = "Today", Condition = "Partly Cloudy", HighTemp = 32, LowTemp = 21, RainChance = 15, Icon = "🌤️" },
                    new DailyForecast { DayName = "Tomorrow", Condition = "Sunny", HighTemp = 34, LowTemp = 22, RainChance = 5, Icon = "☀️" },
                    new DailyForecast { DayName = "Thu", Condition = "Light Rain", HighTemp = 29, LowTemp = 20, RainChance = 65, Icon = "🌧️" },
                    new DailyForecast { DayName = "Fri", Condition = "Thunderstorm", HighTemp = 27, LowTemp = 19, RainChance = 80, Icon = "⛈️" },
                    new DailyForecast { DayName = "Sat", Condition = "Clear Sky", HighTemp = 31, LowTemp = 20, RainChance = 10, Icon = "☀️" }
                }
            };

            Tasks = new List<FarmTaskItem>
            {
                new FarmTaskItem { Id = "t-1", ParcelId = "p-1", Title = "Irrigate Wheat Crop", Subtitle = "Apply 2 hours drip/flood irrigation to Parcel #1", Category = "Irrigation", DueDate = DateTime.Today, IsCompleted = false, Priority = "High", Icon = "💧" },
                new FarmTaskItem { Id = "t-2", ParcelId = "p-1", Title = "Aphid Pest Inspection", Subtitle = "Check lower leaf surfaces for yellowing aphids", Category = "Pest Inspection", DueDate = DateTime.Today, IsCompleted = true, Priority = "Medium", Icon = "🔍" },
                new FarmTaskItem { Id = "t-3", ParcelId = "p-1", Title = "Second Nitrogen Dose", Subtitle = "Broadcast 45kg Urea per acre before rain", Category = "Fertilizer", DueDate = DateTime.Today.AddDays(1), IsCompleted = false, Priority = "High", Icon = "🌱" }
            };

            AgriNews = new List<AgriNewsItem>
            {
                new AgriNewsItem { Id = "n-1", Title = "PM-Kisan 17th Installment ₹2000 Transferred to Farmers", Category = "Government Scheme", Summary = "Check your bank account status or Aadhaar seed status on PM Kisan portal.", DateText = "Today", ImageUrl = "https://images.unsplash.com/photo-1592982537447-7440770cbfc9?auto=format&fit=crop&w=500&q=80" },
                new AgriNewsItem { Id = "n-2", Title = "50% Subsidy on Tractor Purchase & Implements in MP", Category = "Subsidy", Summary = "Applications open for Agriculture Engineering scheme for Rotavators and Tractors.", DateText = "Yesterday", ImageUrl = "https://images.unsplash.com/photo-1544161515-4ab6ce6db874?auto=format&fit=crop&w=500&q=80" },
                new AgriNewsItem { Id = "n-3", Title = "Kisan Credit Card (KCC) Instant Loan up to ₹3 Lakh", Category = "Credit", Summary = "Concessional interest rate of 4% for prompt repayment.", DateText = "2 Days Ago", ImageUrl = "https://images.unsplash.com/photo-1500382017468-9049fed747ef?auto=format&fit=crop&w=500&q=80" }
            };

            Helplines = new List<HelplineItem>
            {
                new HelplineItem { Id = "h-1", Name = "Kisan Call Center (Toll-Free)", Role = "Agri Expert Advice", Phone = "1800-180-1551", Location = "All India", Category = "Government Helpline" },
                new HelplineItem { Id = "h-2", Name = "District Agriculture Office", Role = "Subsidy & Fertilizer Officer", Phone = "07642-220145", Location = "Mandla District", Category = "Local Officer" },
                new HelplineItem { Id = "h-3", Name = "Krishi Vigyan Kendra (KVK)", Role = "Crop Scientist", Phone = "+91 94251 99887", Location = "Mandla MP", Category = "Scientist" }
            };

            // Disease Library
            DiseaseLibrary = new List<DiseaseDetectionResult>
            {
                new DiseaseDetectionResult { Id = "d-1", CropName = "Wheat", DiseaseName = "Yellow Rust (Puccinia striiformis)", Severity = "High", ConfidencePercent = 92, Symptoms = "Yellow-orange stripe-like pustules on leaves running parallel to leaf veins. Leaves turn yellow and dry prematurely.", Treatment = "Spray Propiconazole 25% EC @ 1ml/litre water immediately. Repeat after 15 days if needed.", PesticideName = "Propiconazole 25% EC (Tilt)", Dosage = "1 ml per litre of water, 200L spray per acre", PreventionTips = "Use resistant varieties like HD-2967 or PBW-343. Avoid late sowing.", ImageUrl = "https://images.unsplash.com/photo-1574323347407-f5e1ad6d020b?auto=format&fit=crop&w=400&q=80", Icon = "🟡" },
                new DiseaseDetectionResult { Id = "d-2", CropName = "Wheat", DiseaseName = "Aphid Infestation (Sitobion avenae)", Severity = "Medium", ConfidencePercent = 88, Symptoms = "Colonies of small green insects on ears and flag leaves. Honeydew secretion causes sooty mold. Stunted grain filling.", Treatment = "Spray Imidacloprid 17.8% SL @ 50ml per acre in 150L water. Best spray time: after 3 PM.", PesticideName = "Imidacloprid 17.8% SL", Dosage = "50 ml per acre in 150L water", PreventionTips = "Avoid excessive nitrogen. Monitor from January onwards. Natural predators like ladybird beetles help.", ImageUrl = "https://images.unsplash.com/photo-1530836369250-ef72a3f5cda8?auto=format&fit=crop&w=400&q=80", Icon = "🐛" },
                new DiseaseDetectionResult { Id = "d-3", CropName = "Paddy", DiseaseName = "Blast Disease (Magnaporthe oryzae)", Severity = "Critical", ConfidencePercent = 95, Symptoms = "Spindle-shaped lesions with grey center and brown margins on leaves. Neck blast causes panicle breakage.", Treatment = "Spray Tricyclazole 75% WP @ 0.6g/litre or Isoprothiolane 40% EC @ 1.5ml/litre.", PesticideName = "Tricyclazole 75% WP (Beam)", Dosage = "0.6g per litre, 200L spray per acre", PreventionTips = "Avoid excess nitrogen. Use resistant varieties. Maintain proper spacing.", ImageUrl = "https://images.unsplash.com/photo-1536054953991-889e37e58ba5?auto=format&fit=crop&w=400&q=80", Icon = "🍂" },
                new DiseaseDetectionResult { Id = "d-4", CropName = "Soybean", DiseaseName = "Yellow Mosaic Virus (MYMV)", Severity = "High", ConfidencePercent = 90, Symptoms = "Bright yellow mosaic pattern on leaves. Reduced pod formation. Plants stunted with curled leaves.", Treatment = "Remove infected plants. Control whitefly vector by spraying Thiamethoxam 25% WG @ 100g/acre.", PesticideName = "Thiamethoxam 25% WG (Actara)", Dosage = "100g per acre in 200L water", PreventionTips = "Use MYMV-resistant varieties like JS-9560 or JS-335. Early sowing before June 25.", ImageUrl = "https://images.unsplash.com/photo-1595855759920-86582396756a?auto=format&fit=crop&w=400&q=80", Icon = "🟨" },
                new DiseaseDetectionResult { Id = "d-5", CropName = "Cotton", DiseaseName = "Pink Bollworm (Pectinophora gossypiella)", Severity = "Critical", ConfidencePercent = 87, Symptoms = "Rosette flowers, double seeds fused together, pink larvae inside open bolls. Significant yield and fiber quality loss.", Treatment = "Install pheromone traps @ 5/acre. Spray Profenophos 50% EC @ 2ml/litre for heavy infestation.", PesticideName = "Profenophos 50% EC", Dosage = "2 ml per litre, 200L per acre", PreventionTips = "Timely picking of open bolls. Destroy crop residue after harvest. Use Bt cotton varieties.", ImageUrl = "https://images.unsplash.com/photo-1605000797499-95a51c5269ae?auto=format&fit=crop&w=400&q=80", Icon = "🐛" },
                new DiseaseDetectionResult { Id = "d-6", CropName = "Chana", DiseaseName = "Wilt (Fusarium oxysporum)", Severity = "High", ConfidencePercent = 85, Symptoms = "Sudden wilting and drying of plants. Root shows brown discoloration when cut. Usually appears in patches.", Treatment = "Seed treatment with Trichoderma viride @ 4g/kg seed. Apply Carbendazim 50% WP drench.", PesticideName = "Carbendazim 50% WP (Bavistin)", Dosage = "2g per litre as soil drench", PreventionTips = "Crop rotation with cereals. Use wilt-resistant varieties like JG-62, JG-74.", ImageUrl = "https://images.unsplash.com/photo-1515150144380-bca9f1650ed9?auto=format&fit=crop&w=400&q=80", Icon = "🥀" }
            };

            // Soil Health Data
            SoilHealth = new SoilHealthData
            {
                ParcelName = "Bijadandi Farm",
                SoilType = "Black Cotton Soil",
                PH = 7.2,
                PHStatus = "Neutral",
                NitrogenKgHa = 210,
                NitrogenStatus = "Medium",
                PhosphorusKgHa = 18,
                PhosphorusStatus = "Low",
                PotassiumKgHa = 280,
                PotassiumStatus = "High",
                OrganicCarbonPercent = 0.52,
                OrganicCarbonStatus = "Medium",
                ElectricalConductivity = 0.35,
                Recommendation = "Apply DAP @ 50kg/acre for Phosphorus boost. Maintain organic matter with FYM @ 2 tons/acre. Zinc Sulphate @ 10kg/acre recommended for Wheat crop.",
                SampleDate = "15-Jun-2025",
                LabName = "Krishi Vigyan Kendra, Mandla",
                CardNumber = "MP/MDL/2025/00347"
            };

            SoilTestLabs = new List<SoilTestLab>
            {
                new SoilTestLab { Name = "Krishi Vigyan Kendra (KVK)", Address = "Krishi Nagar, Mandla, MP 481661", Phone = "+91 94251 99887", DistanceKm = "3.2 km", Timings = "Mon-Sat: 9 AM - 5 PM" },
                new SoilTestLab { Name = "District Soil Testing Lab", Address = "Collectorate Campus, Mandla", Phone = "07642-220145", DistanceKm = "5.8 km", Timings = "Mon-Fri: 10 AM - 4 PM" },
                new SoilTestLab { Name = "JNKVV Regional Lab", Address = "Jabalpur Road, Mandla", Phone = "+91 76422-32100", DistanceKm = "12.4 km", Timings = "Mon-Sat: 9 AM - 5 PM" }
            };

            // Government Schemes
            GovernmentSchemes = new List<GovernmentScheme>
            {
                new GovernmentScheme { Id = "gs-1", SchemeName = "PM-Kisan Samman Nidhi", Ministry = "Ministry of Agriculture", Category = "Income Support", BenefitSummary = "₹6,000/year directly to farmer's bank account in 3 installments of ₹2,000 each.", Eligibility = "All landholding farmer families with cultivable land. Aadhaar-linked bank account required.", HowToApply = "Apply online at pmkisan.gov.in or visit nearest CSC center with Aadhaar and land records.", Deadline = "Open (Rolling)", AmountOrBenefit = "₹6,000/year", Icon = "💰" },
                new GovernmentScheme { Id = "gs-2", SchemeName = "Pradhan Mantri Fasal Bima Yojana (PMFBY)", Ministry = "Ministry of Agriculture", Category = "Insurance", BenefitSummary = "Crop insurance at just 2% premium for Kharif, 1.5% for Rabi. Government pays remaining premium.", Eligibility = "All farmers growing notified crops in notified areas. Both loanee and non-loanee farmers.", HowToApply = "Apply through bank, CSC, or pmfby.gov.in before sowing season deadline.", Deadline = "Kharif: 31 Jul | Rabi: 31 Dec", AmountOrBenefit = "Full sum insured coverage", Icon = "🛡️" },
                new GovernmentScheme { Id = "gs-3", SchemeName = "Kisan Credit Card (KCC)", Ministry = "Ministry of Finance", Category = "Credit", BenefitSummary = "Short-term crop loan up to ₹3 Lakh at 4% interest (with subvention). Flexible repayment.", Eligibility = "All farmers, tenant farmers, sharecroppers, SHGs. Land records or tenant agreement required.", HowToApply = "Apply at nearest bank branch (SBI, PNB, Co-op Bank) with land papers and Aadhaar.", Deadline = "Open (Anytime)", AmountOrBenefit = "Up to ₹3 Lakh @ 4%", Icon = "💳" },
                new GovernmentScheme { Id = "gs-4", SchemeName = "Sub-Mission on Agri Mechanization (SMAM)", Ministry = "Ministry of Agriculture", Category = "Equipment", BenefitSummary = "40-50% subsidy on purchase of tractors, rotavators, harvesters, and farm implements.", Eligibility = "Small and marginal farmers. SC/ST/Women farmers get up to 50% subsidy.", HowToApply = "Apply online at agrimachinery.nic.in. Upload Aadhaar, land records, bank details.", Deadline = "Open (Subject to budget)", AmountOrBenefit = "40-50% Subsidy", Icon = "🚜" },
                new GovernmentScheme { Id = "gs-5", SchemeName = "Soil Health Card Scheme", Ministry = "Ministry of Agriculture", Category = "Subsidy", BenefitSummary = "Free soil testing and printed health card with crop-wise fertilizer recommendations.", Eligibility = "All farmers. Soil samples collected by agriculture department every 2 years.", HowToApply = "Contact nearest KVK or District Agriculture Office for free soil sample collection.", Deadline = "Ongoing", AmountOrBenefit = "Free Soil Test", Icon = "🧪" },
                new GovernmentScheme { Id = "gs-6", SchemeName = "e-NAM (National Agriculture Market)", Ministry = "Ministry of Agriculture", Category = "Subsidy", BenefitSummary = "Online trading platform connecting mandis. Transparent price discovery and direct payment to farmers.", Eligibility = "All farmers selling produce at registered APMC mandis. Aadhaar and bank account required.", HowToApply = "Register at enam.gov.in or through local mandi office. Link bank account for payments.", Deadline = "Open", AmountOrBenefit = "Better Mandi Prices", Icon = "📊" },
                new GovernmentScheme { Id = "gs-7", SchemeName = "PM-KUSUM (Solar Pump Scheme)", Ministry = "Ministry of New & Renewable Energy", Category = "Subsidy", BenefitSummary = "60% subsidy on solar water pumps (2HP-10HP). Earn by selling surplus solar power to grid.", Eligibility = "Farmers with irrigation needs. Priority for areas with unreliable grid power.", HowToApply = "Apply through state DISCOM or mnre.gov.in portal. Submit land and borewell documents.", Deadline = "Open (State-wise)", AmountOrBenefit = "60% Subsidy on Solar Pumps", Icon = "☀️" }
            };

            // Loan Products
            LoanProducts = new List<LoanProduct>
            {
                new LoanProduct { Id = "l-1", LoanType = "Kisan Credit Card (KCC)", BankName = "State Bank of India", InterestRatePercent = 7.0, SubventionRatePercent = 3.0, MaxAmountLakh = 3.0m, MaxTenureMonths = 12, RepaymentType = "Lump Sum at Harvest", DocumentsRequired = "Aadhaar Card, Land Records (Khasra/B1), Passport Photo, Bank Passbook", Features = "No collateral up to ₹1.6L • ATM withdrawal • Crop insurance auto-bundled", Icon = "💳" },
                new LoanProduct { Id = "l-2", LoanType = "Agri Term Loan", BankName = "Punjab National Bank", InterestRatePercent = 8.5, SubventionRatePercent = 1.0, MaxAmountLakh = 10.0m, MaxTenureMonths = 60, RepaymentType = "Monthly EMI", DocumentsRequired = "Aadhaar, PAN Card, Land Documents, Project Report, 2 Passport Photos, Income Proof", Features = "For drip irrigation, dairy, poultry, land development • Moratorium period available", Icon = "🏦" },
                new LoanProduct { Id = "l-3", LoanType = "Farm Mechanization Loan", BankName = "Bank of India", InterestRatePercent = 9.0, SubventionRatePercent = 0, MaxAmountLakh = 15.0m, MaxTenureMonths = 84, RepaymentType = "Monthly EMI", DocumentsRequired = "Aadhaar, Land Records, Quotation of Equipment, Bank Statement (6 months)", Features = "For tractor, harvester, rotavator purchase • Up to 85% financing • Combine with SMAM subsidy", Icon = "🚜" },
                new LoanProduct { Id = "l-4", LoanType = "Kisan Credit Card (KCC)", BankName = "District Co-op Bank, Mandla", InterestRatePercent = 7.0, SubventionRatePercent = 3.0, MaxAmountLakh = 1.6m, MaxTenureMonths = 12, RepaymentType = "Lump Sum at Harvest", DocumentsRequired = "Aadhaar, Ration Card, Khasra/B1, Society Membership", Features = "Zero processing fee • Local branch access • Quick 7-day approval", Icon = "🏘️" }
            };

            // Insurance Crops
            InsuranceCrops = new List<InsuranceCropInfo>
            {
                new InsuranceCropInfo { CropName = "Paddy (Rice)", Season = "Kharif", PremiumRatePercent = 2.0, SumInsuredPerAcre = 32000, GovtSubsidyPercent = 96.875, FarmerPremiumPerAcre = 640, CoverageDetails = "Sowing failure, mid-season crop loss, post-harvest losses up to 14 days" },
                new InsuranceCropInfo { CropName = "Soybean", Season = "Kharif", PremiumRatePercent = 2.0, SumInsuredPerAcre = 28000, GovtSubsidyPercent = 95.5, FarmerPremiumPerAcre = 560, CoverageDetails = "Prevented sowing, standing crop loss, localized calamities" },
                new InsuranceCropInfo { CropName = "Maize", Season = "Kharif", PremiumRatePercent = 2.0, SumInsuredPerAcre = 22000, GovtSubsidyPercent = 94.0, FarmerPremiumPerAcre = 440, CoverageDetails = "Drought, flood, hailstorm, pest/disease attack, fire" },
                new InsuranceCropInfo { CropName = "Cotton", Season = "Kharif", PremiumRatePercent = 5.0, SumInsuredPerAcre = 45000, GovtSubsidyPercent = 90.0, FarmerPremiumPerAcre = 2250, CoverageDetails = "All weather perils, pest/disease, prevented sowing" },
                new InsuranceCropInfo { CropName = "Wheat", Season = "Rabi", PremiumRatePercent = 1.5, SumInsuredPerAcre = 35000, GovtSubsidyPercent = 97.14, FarmerPremiumPerAcre = 525, CoverageDetails = "Frost, hailstorm, unseasonal rain, flood, drought" },
                new InsuranceCropInfo { CropName = "Chana (Gram)", Season = "Rabi", PremiumRatePercent = 1.5, SumInsuredPerAcre = 25000, GovtSubsidyPercent = 96.0, FarmerPremiumPerAcre = 375, CoverageDetails = "All weather and biological perils, post-harvest loss" },
                new InsuranceCropInfo { CropName = "Mustard", Season = "Rabi", PremiumRatePercent = 1.5, SumInsuredPerAcre = 30000, GovtSubsidyPercent = 96.67, FarmerPremiumPerAcre = 450, CoverageDetails = "Frost, hailstorm, unseasonal rain, aphid attack" }
            };

            // Spray Calendar for Wheat
            SpraySchedule = new List<SprayScheduleItem>
            {
                new SprayScheduleItem { CropName = "Wheat", CropStage = "Sowing", StageOrder = 1, PestOrDisease = "Termite & Seed-borne diseases", PesticideName = "Chlorpyriphos 20% EC + Thiram 75% WP", DosagePerAcre = "Seed treatment: 5ml Chlorpyriphos + 3g Thiram per kg seed", WaterPerAcre = "Seed coating", BestTimingWindow = "Before sowing", WeatherNote = "Treat seeds 24 hours before sowing for best absorption", SafetyPrecaution = "Wear gloves. Do not eat/drink while treating seeds.", Icon = "🌱" },
                new SprayScheduleItem { CropName = "Wheat", CropStage = "Vegetative", StageOrder = 2, PestOrDisease = "Broadleaf Weeds (Bathua, Satyanashi)", PesticideName = "2,4-D Sodium Salt 80% WP", DosagePerAcre = "250g per acre in 200L water", WaterPerAcre = "200 Litres", BestTimingWindow = "25-35 Days After Sowing (DAS)", WeatherNote = "Spray on calm, sunny mornings. Avoid if rain expected within 6 hours.", SafetyPrecaution = "Keep away from pulses and vegetable crops. Use flat fan nozzle.", Icon = "🌿" },
                new SprayScheduleItem { CropName = "Wheat", CropStage = "Vegetative", StageOrder = 2, PestOrDisease = "Grassy Weeds (Phalaris, Wild Oat)", PesticideName = "Clodinafop-propargyl 15% WP (Topik)", DosagePerAcre = "160g per acre in 200L water", WaterPerAcre = "200 Litres", BestTimingWindow = "30-35 Days After Sowing", WeatherNote = "Soil should have adequate moisture for best results", SafetyPrecaution = "Do not mix with 2,4-D. Apply separately.", Icon = "🌾" },
                new SprayScheduleItem { CropName = "Wheat", CropStage = "Flowering", StageOrder = 3, PestOrDisease = "Yellow Rust (Stripe Rust)", PesticideName = "Propiconazole 25% EC (Tilt)", DosagePerAcre = "200ml per acre in 200L water", WaterPerAcre = "200 Litres", BestTimingWindow = "At first appearance of yellow pustules (Jan-Feb)", WeatherNote = "Spray on dry day. Avoid if temperature > 35°C.", SafetyPrecaution = "Use protective mask. Wash hands thoroughly after spraying.", Icon = "🟡" },
                new SprayScheduleItem { CropName = "Wheat", CropStage = "Flowering", StageOrder = 3, PestOrDisease = "Aphid Infestation", PesticideName = "Imidacloprid 17.8% SL (Confidor)", DosagePerAcre = "50ml per acre in 150L water", WaterPerAcre = "150 Litres", BestTimingWindow = "When 10-15 aphids per ear head seen (Feb-Mar)", WeatherNote = "Best spray time: After 3 PM when bees are less active", SafetyPrecaution = "Toxic to bees. Never spray during morning flowering hours.", Icon = "🐛" },
                new SprayScheduleItem { CropName = "Wheat", CropStage = "Maturity", StageOrder = 4, PestOrDisease = "Grain Storage Pests (post-harvest)", PesticideName = "Aluminium Phosphide tablets (Celphos)", DosagePerAcre = "3 tablets per tonne of stored grain", WaterPerAcre = "Fumigation", BestTimingWindow = "After harvesting and threshing, before storage", WeatherNote = "Seal storage godown completely for 7 days during fumigation", SafetyPrecaution = "HIGHLY TOXIC gas. Only trained personnel should handle. Keep away from living areas.", Icon = "🏭" }
            };

            // Farm Expenses (Demo Data)
            FarmExpenses = new List<FarmExpenseItem>
            {
                new FarmExpenseItem { Id = "e-1", Date = DateTime.Today.AddDays(-45), Category = "Seeds", Description = "GW-322 Wheat Seed (100 kg)", Amount = 4500, TransactionType = "Expense", Icon = "🌾" },
                new FarmExpenseItem { Id = "e-2", Date = DateTime.Today.AddDays(-44), Category = "Fertilizer", Description = "DAP 2 Bags (50kg each) - Basal Dose", Amount = 2700, TransactionType = "Expense", Icon = "🧪" },
                new FarmExpenseItem { Id = "e-3", Date = DateTime.Today.AddDays(-43), Category = "Equipment", Description = "Tractor Rental - Land Preparation (4 hrs)", Amount = 3200, TransactionType = "Expense", Icon = "🚜" },
                new FarmExpenseItem { Id = "e-4", Date = DateTime.Today.AddDays(-42), Category = "Labour", Description = "Sowing Labour (3 workers × 1 day)", Amount = 1500, TransactionType = "Expense", Icon = "👷" },
                new FarmExpenseItem { Id = "e-5", Date = DateTime.Today.AddDays(-30), Category = "Fertilizer", Description = "Urea 2 Bags - First Top Dressing", Amount = 1200, TransactionType = "Expense", Icon = "🧪" },
                new FarmExpenseItem { Id = "e-6", Date = DateTime.Today.AddDays(-20), Category = "Pesticide", Description = "2,4-D Herbicide Spray + Labour", Amount = 800, TransactionType = "Expense", Icon = "🧴" },
                new FarmExpenseItem { Id = "e-7", Date = DateTime.Today.AddDays(-10), Category = "Fuel", Description = "Diesel for Pump Set (20L)", Amount = 1800, TransactionType = "Expense", Icon = "⛽" },
                new FarmExpenseItem { Id = "e-8", Date = DateTime.Today.AddDays(-5), Category = "Sales", Description = "Sold 10 Qtl Wheat @ ₹2520/Qtl at Mandla Mandi", Amount = 25200, TransactionType = "Income", Icon = "💰" },
                new FarmExpenseItem { Id = "e-9", Date = DateTime.Today.AddDays(-2), Category = "Sales", Description = "PM-Kisan Installment Credit (17th)", Amount = 2000, TransactionType = "Income", Icon = "🏛️" }
            };
        }

        // Existing methods
        public async Task AddLandParcelAsync(LandParcel parcel)
        {
            Parcels.Add(parcel);
            User.ActiveParcelId = parcel.Id;
            await _dbService.SaveParcelAsync(parcel, User.Id);
            await _dbService.SaveUserAsync(User);
            NotifyStateChanged();
        }

        public async Task<bool> BookTractorAsync(RentalBooking booking)
        {
            booking.UserId = User.Id;
            Bookings.Insert(0, booking);
            var saved = await _dbService.SaveBookingAsync(booking);
            NotifyStateChanged();
            return saved;
        }

        public void AddCustomTractor(TractorItem item)
        {
            Tractors.Insert(0, item);
            _ = _dbService.SaveTractorAsync(item);
            NotifyStateChanged();
        }

        public void ToggleTaskCompletion(string taskId)
        {
            var t = Tasks.FirstOrDefault(x => x.Id == taskId);
            if (t != null)
            {
                t.IsCompleted = !t.IsCompleted;
                _ = _dbService.SaveTaskAsync(t, User.Id);
                NotifyStateChanged();
            }
        }

        public void AddFarmTask(FarmTaskItem task)
        {
            Tasks.Insert(0, task);
            _ = _dbService.SaveTaskAsync(task, User.Id);
            NotifyStateChanged();
        }

        public void SetActiveParcel(string parcelId)
        {
            User.ActiveParcelId = parcelId;
            NotifyStateChanged();
        }

        // New methods for new features
        public void AddFarmExpense(FarmExpenseItem expense)
        {
            FarmExpenses.Insert(0, expense);
            _ = _dbService.SaveFarmExpenseAsync(expense, User.Id);
            NotifyStateChanged();
        }

        public decimal GetTotalIncome() => FarmExpenses.Where(e => e.TransactionType == "Income").Sum(e => e.Amount);
        public decimal GetTotalExpenses() => FarmExpenses.Where(e => e.TransactionType == "Expense").Sum(e => e.Amount);
        public decimal GetNetProfitLoss() => GetTotalIncome() - GetTotalExpenses();

        public List<GovernmentScheme> GetSchemesByCategory(string category)
        {
            if (string.IsNullOrEmpty(category) || category == "All")
                return GovernmentSchemes;
            return GovernmentSchemes.Where(s => s.Category == category).ToList();
        }

        public List<SprayScheduleItem> GetSprayByStage(string stage)
        {
            if (string.IsNullOrEmpty(stage) || stage == "All")
                return SpraySchedule;
            return SpraySchedule.Where(s => s.CropStage == stage).ToList();
        }

        // Authentication & User Management Methods
        /// <summary>The person is a KarshCMS account. What only this product needs, such as language and district, is kept in its own table.</summary>
        private async Task SignInAsync()
        {
            var id = "kc-" + _account.Id;
            var mine = Users.FirstOrDefault(u => u.Id == id) ?? new UserProfile { Id = id, PhoneNumber = "", AvatarUrl = "", PasswordHash = "", ActiveParcelId = "", Role = "Farmer", CreatedAt = DateTime.UtcNow };
            mine.FullName = _account.FullName; mine.Email = _account.Email; mine.IsActive = true; mine.LastLoginAt = DateTime.UtcNow;
            if (_account.Admin) mine.Role = "Admin"; else if (mine.Role == "Admin") mine.Role = "Farmer";
            if (!Users.Contains(mine)) Users.Insert(0, mine);
            await _dbService.SaveUserAsync(mine);
            User = mine;
            IsAuthenticated = true;
        }

        public Task<bool> LoginAsync(string identifier, string passwordOrPin) { _account.SignIn(); return Task.FromResult(false); }

        public void Logout() => _account.SignOut();

        /// <summary>Saves the KarshCMS account, then this product's own details of the person.</summary>
        private async Task<bool> SavePersonAsync(UserProfile person, long id)
        {
            try
            {
                var (saved, _) = await _people.Save("farm_tractor", "farm", People, id, new() { ["Name"] = person.FullName, ["Email"] = person.Email, ["Role"] = person.Role, ["Status"] = person.IsActive ? "Active" : "Suspended" });
                person.Id = "kc-" + saved.Id; person.PasswordHash = "";
                return await _dbService.SaveUserAsync(person);
            }
            catch (KarshCMS.Core.Engine.UserError e) { LastPeopleError = e.Message; return false; }
        }
        public string LastPeopleError { get; private set; } = "";
        private static long Number(string id) => long.TryParse(id.Replace("kc-", ""), out var n) ? n : 0;

        public async Task<bool> CreateUserAsync(UserProfile newUser)
        {
            if (newUser == null || !await SavePersonAsync(newUser, 0)) return false;
            Users.Insert(0, newUser);
            NotifyStateChanged();
            return true;
        }

        public async Task<bool> UpdateUserAsync(UserProfile updatedUser)
        {
            if (updatedUser == null) return false;
            // Anyone may change their own details here. Other people's accounts are for administrators.
            if (!(updatedUser.Id == User.Id && !IsAdmin ? await _dbService.SaveUserAsync(updatedUser) : await SavePersonAsync(updatedUser, Number(updatedUser.Id)))) return false;
            var idx = Users.FindIndex(u => u.Id == updatedUser.Id);
            if (idx >= 0) Users[idx] = updatedUser;
            if (User.Id == updatedUser.Id) User = updatedUser;
            NotifyStateChanged();
            return true;
        }

        /// <summary>Accounts are suspended, never deleted, because other products use them too.</summary>
        public Task<bool> DeleteUserAsync(string userId) => SetActiveAsync(userId, false);
        public Task<bool> ToggleUserStatusAsync(string userId) => SetActiveAsync(userId, Users.FirstOrDefault(u => u.Id == userId)?.IsActive != true);
        private async Task<bool> SetActiveAsync(string userId, bool active)
        {
            var user = Users.FirstOrDefault(u => u.Id == userId);
            if (user == null || user.Id == User.Id) return false;
            var before = user.IsActive; user.IsActive = active;
            var saved = await SavePersonAsync(user, Number(user.Id)); if (!saved) user.IsActive = before;
            NotifyStateChanged();
            return saved;
        }

        public async Task<bool> SaveSystemSettingsAsync(AppConfig settings)
        {
            if (settings == null) return false;
            SystemSettings = settings;
            var saved = await _dbService.SaveAppSettingsAsync(settings);
            NotifyStateChanged();
            return saved;
        }

        public void NotifyStateChanged() => OnStateChanged?.Invoke();
    }
}
