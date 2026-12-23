using System;
using System.Collections.Generic;

namespace FarmTractor.Shared.Models
{
    public class UserProfile
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string PhoneNumber { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Role { get; set; } = "Farmer"; // "Farmer", "Admin", "EquipmentOwner"
        public string PasswordHash { get; set; } = ""; // not used: people sign in with KarshCMS
        public string AvatarUrl { get; set; } = "https://images.unsplash.com/photo-1507003211169-0a1dd7228f2d?auto=format&fit=crop&w=150&q=80";
        public bool IsActive { get; set; } = true;
        public string SelectedLanguage { get; set; } = "en"; // Default English
        public string SelectedState { get; set; } = "Madhya Pradesh";
        public string SelectedDistrict { get; set; } = "Mandla";
        public string ActiveParcelId { get; set; } = "p-1";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? LastLoginAt { get; set; }
    }

    public class LandParcel
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string UserId { get; set; } = string.Empty;
        public string ParcelName { get; set; } = "Bijadandi Farm";
        public double AreaSize { get; set; } = 2.50;
        public string Unit { get; set; } = "Acres"; // Acres, Hectares, Guntas, Cents
        public string Village { get; set; } = "Bijadandi";
        public string District { get; set; } = "Mandla";
        public string State { get; set; } = "MP";
        public string SoilType { get; set; } = "Black Cotton Soil";
        public string PrimaryCrop { get; set; } = "Wheat";
        public bool IsPrimary { get; set; } = true;
    }

    public class TractorItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public string Brand { get; set; } = string.Empty;
        public int HorsePower { get; set; }
        public string DriveType { get; set; } = "4WD"; // 2WD, 4WD, Rotary, Track
        public decimal HourlyRate { get; set; }
        public decimal DailyRate { get; set; }
        public decimal AcreRate { get; set; } = 1200;
        public string Location { get; set; } = string.Empty;
        public string OwnerName { get; set; } = string.Empty;
        public string OwnerPhone { get; set; } = string.Empty;
        public double Rating { get; set; } = 4.8;
        public int TotalRentals { get; set; } = 34;
        public bool HasDriver { get; set; } = true;
        public string ImageUrl { get; set; } = string.Empty;
        public string Category { get; set; } = "Tractor"; // Tractor, Rotavator, Harvester, Cultivator, Seed Drill, Sprayer, Trolley
        public string Features { get; set; } = "High Fuel Efficiency, Hydro Braking";
        public bool IsAvailable { get; set; } = true;
        public string Description { get; set; } = "Heavy duty machinery ideal for deep tilling, seed bed preparation, and harvesting.";
    }

    public class RentalBooking
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string BookingNumber { get; set; } = $"FT-{Random.Shared.Next(10000, 99999)}";
        public string UserId { get; set; } = string.Empty;
        public string TractorId { get; set; } = string.Empty;
        public string TractorName { get; set; } = string.Empty;
        public string TractorBrand { get; set; } = string.Empty;
        public string ParcelId { get; set; } = string.Empty;
        public string ParcelName { get; set; } = string.Empty;
        public DateTime StartDate { get; set; } = DateTime.Today.AddDays(1);
        public DateTime EndDate { get; set; } = DateTime.Today.AddDays(1);
        public int HoursRequested { get; set; } = 4;
        public decimal TotalAmount { get; set; }
        public bool IncludeDriver { get; set; } = true;
        public string Status { get; set; } = "Confirmed"; // Pending, Confirmed, Active, Completed, Cancelled
        public string PaymentMethod { get; set; } = "Cash After Service"; // Cash, UPI, Netbanking, Pay Later
        public string PaymentStatus { get; set; } = "Pending";
        public string DeliveryLocation { get; set; } = "Bijadandi Farm, Mandla";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class WeatherInfo
    {
        public string Location { get; set; } = "Mandla, MP";
        public int TemperatureC { get; set; } = 28;
        public int HighTempC { get; set; } = 32;
        public int LowTempC { get; set; } = 21;
        public string Condition { get; set; } = "Partly Cloudy";
        public int RainProbabilityPercent { get; set; } = 15;
        public int HumidityPercent { get; set; } = 60;
        public int WindSpeedKmH { get; set; } = 14;
        public string SprayAdvisory { get; set; } = "Ideal spray conditions today between 2:00 PM and 6:00 PM.";
        public List<DailyForecast> Forecast { get; set; } = new();
    }

    public class DailyForecast
    {
        public string DayName { get; set; } = string.Empty;
        public string Condition { get; set; } = string.Empty;
        public int HighTemp { get; set; }
        public int LowTemp { get; set; }
        public int RainChance { get; set; }
        public string Icon { get; set; } = "☀️";
    }

    public class CropAdvisoryItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string CropName { get; set; } = "Wheat";
        public string CropStage { get; set; } = "Flowering Stage";
        public string Category { get; set; } = "Pest Alert";
        public string Title { get; set; } = "Aphid Threat Warning in Humid Weather";
        public string Description { get; set; } = "Aphids suck sap from ears during cloudy weather leading to yield loss.";
        public string RecommendedAction { get; set; } = "Spray Imidacloprid 17.8% SL @ 50ml in 150 liters water per acre after 3 PM.";
        public string Severity { get; set; } = "High";
        public DateTime PostedDate { get; set; } = DateTime.Today;
    }

    public class MandiPriceItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Commodity { get; set; } = "Wheat (Lok-1)";
        public string MarketName { get; set; } = "Mandla Mandi";
        public string District { get; set; } = "Mandla";
        public string State { get; set; } = "Madhya Pradesh";
        public decimal MinPricePerQuintal { get; set; } = 2250;
        public decimal MaxPricePerQuintal { get; set; } = 2680;
        public decimal ModalPricePerQuintal { get; set; } = 2520;
        public string Trend { get; set; } = "Up";
        public decimal PriceChange { get; set; } = 45;
        public DateTime Date { get; set; } = DateTime.Today;
    }

    public class FarmTaskItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string ParcelId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public string Category { get; set; } = "Irrigation";
        public DateTime DueDate { get; set; } = DateTime.Today;
        public bool IsCompleted { get; set; } = false;
        public string Priority { get; set; } = "Medium";
        public string Icon { get; set; } = "🌱";
    }

    public class AgriNewsItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = "Subsidy";
        public string Summary { get; set; } = string.Empty;
        public string DateText { get; set; } = "Today";
        public string ImageUrl { get; set; } = string.Empty;
        public string ActionUrl { get; set; } = "#";
    }

    public class HelplineItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string Category { get; set; } = "Govt Helpline";
    }

    public class DiseaseDetectionResult
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string CropName { get; set; } = string.Empty;
        public string DiseaseName { get; set; } = string.Empty;
        public string Severity { get; set; } = "Medium"; // Low, Medium, High, Critical
        public int ConfidencePercent { get; set; } = 85;
        public string Symptoms { get; set; } = string.Empty;
        public string Treatment { get; set; } = string.Empty;
        public string PesticideName { get; set; } = string.Empty;
        public string Dosage { get; set; } = string.Empty;
        public string PreventionTips { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public string Icon { get; set; } = "🦠";
    }

    public class SoilHealthData
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string ParcelName { get; set; } = "Bijadandi Farm";
        public string SoilType { get; set; } = "Black Cotton Soil";
        public double PH { get; set; } = 7.2;
        public string PHStatus { get; set; } = "Neutral"; // Acidic, Neutral, Alkaline
        public double NitrogenKgHa { get; set; } = 210;
        public string NitrogenStatus { get; set; } = "Medium";
        public double PhosphorusKgHa { get; set; } = 18;
        public string PhosphorusStatus { get; set; } = "Low";
        public double PotassiumKgHa { get; set; } = 280;
        public string PotassiumStatus { get; set; } = "High";
        public double OrganicCarbonPercent { get; set; } = 0.52;
        public string OrganicCarbonStatus { get; set; } = "Medium";
        public double ElectricalConductivity { get; set; } = 0.35;
        public string Recommendation { get; set; } = string.Empty;
        public string SampleDate { get; set; } = "15-Jun-2025";
        public string LabName { get; set; } = "Krishi Vigyan Kendra, Mandla";
        public string CardNumber { get; set; } = "MP/MDL/2025/00347";
    }

    public class SoilTestLab
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string DistanceKm { get; set; } = string.Empty;
        public string Timings { get; set; } = string.Empty;
    }

    public class GovernmentScheme
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string SchemeName { get; set; } = string.Empty;
        public string Ministry { get; set; } = string.Empty;
        public string Category { get; set; } = "Subsidy"; // Subsidy, Credit, Insurance, Equipment, Income Support
        public string BenefitSummary { get; set; } = string.Empty;
        public string Eligibility { get; set; } = string.Empty;
        public string HowToApply { get; set; } = string.Empty;
        public string Deadline { get; set; } = string.Empty;
        public string AmountOrBenefit { get; set; } = string.Empty;
        public string ApplyUrl { get; set; } = "#";
        public string Icon { get; set; } = "🏛️";
        public bool IsActive { get; set; } = true;
    }

    public class LoanProduct
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string LoanType { get; set; } = string.Empty; // KCC, Agri Term Loan, Farm Mechanization
        public string BankName { get; set; } = string.Empty;
        public double InterestRatePercent { get; set; } = 7.0;
        public double SubventionRatePercent { get; set; } = 3.0; // Govt subsidy on interest
        public decimal MaxAmountLakh { get; set; } = 3.0m;
        public int MaxTenureMonths { get; set; } = 60;
        public string RepaymentType { get; set; } = "Monthly EMI";
        public string DocumentsRequired { get; set; } = string.Empty;
        public string Features { get; set; } = string.Empty;
        public string Icon { get; set; } = "🏦";
    }

    public class InsuranceCropInfo
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string CropName { get; set; } = string.Empty;
        public string Season { get; set; } = "Kharif"; // Kharif, Rabi
        public double PremiumRatePercent { get; set; } = 2.0;
        public decimal SumInsuredPerAcre { get; set; } = 25000;
        public double GovtSubsidyPercent { get; set; } = 95;
        public decimal FarmerPremiumPerAcre { get; set; } = 500;
        public string CoverageDetails { get; set; } = string.Empty;
    }

    public class SprayScheduleItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string CropName { get; set; } = "Wheat";
        public string CropStage { get; set; } = "Sowing"; // Sowing, Vegetative, Flowering, Maturity
        public int StageOrder { get; set; } = 1;
        public string PestOrDisease { get; set; } = string.Empty;
        public string PesticideName { get; set; } = string.Empty;
        public string DosagePerAcre { get; set; } = string.Empty;
        public string WaterPerAcre { get; set; } = "150 Litres";
        public string BestTimingWindow { get; set; } = string.Empty;
        public string WeatherNote { get; set; } = string.Empty;
        public string SafetyPrecaution { get; set; } = string.Empty;
        public string Icon { get; set; } = "🧪";
    }

    public class FarmExpenseItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public DateTime Date { get; set; } = DateTime.Today;
        public string Category { get; set; } = "Seeds"; // Seeds, Fertilizer, Pesticide, Labour, Equipment, Fuel, Transport, Sales, Other
        public string Description { get; set; } = string.Empty;
        public decimal Amount { get; set; } = 0;
        public string TransactionType { get; set; } = "Expense"; // Income, Expense
        public string ParcelName { get; set; } = "Bijadandi Farm";
        public string Icon { get; set; } = "🌾";
    }

    public class AppConfig
    {
        public string AppName { get; set; } = "KarshFarm";
        public string AppTagline { get; set; } = "Farm Tractor & Smart Agriculture Hub";
        public string AppLogoUrl { get; set; } = "karshfarm_logo.svg";
        public string OrganizationName { get; set; } = "KarshFarm Technologies Pvt. Ltd.";
        public string OfficeAddress { get; set; } = "Krishi Bhawan, Sector 4, Mandla Road, Jabalpur, Madhya Pradesh - 482001";
        public string ContactPhone { get; set; } = "+91 9826123456";
        public string HelpDeskNumber { get; set; } = "1800-180-1551";
        public string SupportEmail { get; set; } = "support@karshfarm.com";
        public string WebsiteUrl { get; set; } = "https://karshfarm.com";
        public string GstNumber { get; set; } = "23AABCK1234F1Z5";
        public string DefaultCurrency { get; set; } = "INR (₹)";
        public string DefaultLanguage { get; set; } = "en";
        public bool EnableUserRegistration { get; set; } = true;
        public bool EnableSmsNotifications { get; set; } = true;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
