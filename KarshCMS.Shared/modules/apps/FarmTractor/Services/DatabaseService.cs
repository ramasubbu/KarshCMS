using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using KarshCMS.Core.Products;
using KarshCMS.Core.Products.Sql;
using FarmTractor.Shared.Models;

namespace FarmTractor.Shared.Services
{
    public class DatabaseService(ProductAccount account)
    {
        private readonly string _connectionString = account.Database("farm");
        private bool _isInitialized = false;

        public bool IsConnected { get; private set; } = false;
        public string LastError { get; private set; } = string.Empty;

        public async Task<bool> InitializeAsync()
        {
            if (_isInitialized) return true;

            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                IsConnected = true;

                _isInitialized = true;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                IsConnected = false;
                return false;
            }
        }

        /// <summary>Makes the tables and the lists every farm uses. Runs once for each site.</summary>
        public async Task CreateAsync()
        {
            using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();
            await CreateTablesAsync(conn);
            await SeedInitialDataAsync(conn);
        }

        public async Task CreateTablesAsync(MySqlConnection conn)
        {
            var sql = @"
                CREATE TABLE IF NOT EXISTS users (
                    id VARCHAR(64) PRIMARY KEY,
                    phone_number VARCHAR(20),
                    full_name VARCHAR(100),
                    email VARCHAR(100),
                    role VARCHAR(50),
                    password_hash VARCHAR(100),
                    is_active TINYINT(1),
                    selected_language VARCHAR(10),
                    selected_state VARCHAR(50),
                    selected_district VARCHAR(50),
                    active_parcel_id VARCHAR(64),
                    created_at DATETIME,
                    last_login_at DATETIME
                );

                CREATE TABLE IF NOT EXISTS land_parcels (
                    id VARCHAR(64) PRIMARY KEY,
                    user_id VARCHAR(64),
                    parcel_name VARCHAR(100),
                    area_size DOUBLE,
                    unit VARCHAR(20),
                    village VARCHAR(100),
                    district VARCHAR(100),
                    state VARCHAR(50),
                    soil_type VARCHAR(100),
                    primary_crop VARCHAR(100),
                    is_primary TINYINT(1)
                );

                CREATE TABLE IF NOT EXISTS tractors (
                    id VARCHAR(64) PRIMARY KEY,
                    name VARCHAR(100),
                    brand VARCHAR(50),
                    horse_power INT,
                    drive_type VARCHAR(10),
                    hourly_rate DECIMAL(10,2),
                    daily_rate DECIMAL(10,2),
                    acre_rate DECIMAL(10,2),
                    location VARCHAR(100),
                    owner_name VARCHAR(100),
                    owner_phone VARCHAR(20),
                    rating DOUBLE,
                    total_rentals INT,
                    has_driver TINYINT(1),
                    image_url TEXT,
                    category VARCHAR(50),
                    features TEXT,
                    description TEXT,
                    is_available TINYINT(1)
                );

                CREATE TABLE IF NOT EXISTS bookings (
                    id VARCHAR(64) PRIMARY KEY,
                    booking_number VARCHAR(30),
                    user_id VARCHAR(64),
                    tractor_id VARCHAR(64),
                    tractor_name VARCHAR(100),
                    tractor_brand VARCHAR(50),
                    parcel_id VARCHAR(64),
                    parcel_name VARCHAR(100),
                    start_date DATETIME,
                    end_date DATETIME,
                    hours_requested INT,
                    total_amount DECIMAL(10,2),
                    include_driver TINYINT(1),
                    status VARCHAR(30),
                    payment_method VARCHAR(50),
                    payment_status VARCHAR(30),
                    delivery_location VARCHAR(200),
                    created_at DATETIME
                );

                CREATE TABLE IF NOT EXISTS crop_advisories (
                    id VARCHAR(64) PRIMARY KEY,
                    crop_name VARCHAR(50),
                    crop_stage VARCHAR(50),
                    category VARCHAR(50),
                    title VARCHAR(150),
                    description TEXT,
                    recommended_action TEXT,
                    severity VARCHAR(20),
                    posted_date DATETIME
                );

                CREATE TABLE IF NOT EXISTS mandi_prices (
                    id VARCHAR(64) PRIMARY KEY,
                    commodity VARCHAR(100),
                    market_name VARCHAR(100),
                    district VARCHAR(50),
                    state VARCHAR(50),
                    min_price DECIMAL(10,2),
                    max_price DECIMAL(10,2),
                    modal_price DECIMAL(10,2),
                    trend VARCHAR(10),
                    price_change DECIMAL(10,2),
                    date DATETIME
                );

                CREATE TABLE IF NOT EXISTS farm_tasks (
                    id VARCHAR(64) PRIMARY KEY,
                    parcel_id VARCHAR(64),
                    title VARCHAR(150),
                    subtitle VARCHAR(200),
                    category VARCHAR(50),
                    due_date DATETIME,
                    is_completed TINYINT(1),
                    priority VARCHAR(20),
                    icon VARCHAR(20),
                    user_id VARCHAR(64)
                );

                CREATE TABLE IF NOT EXISTS agri_news (
                    id VARCHAR(64) PRIMARY KEY,
                    title VARCHAR(200),
                    category VARCHAR(50),
                    summary TEXT,
                    date_text VARCHAR(50),
                    image_url TEXT,
                    action_url TEXT
                );

                CREATE TABLE IF NOT EXISTS helplines (
                    id VARCHAR(64) PRIMARY KEY,
                    name VARCHAR(100),
                    role VARCHAR(100),
                    phone VARCHAR(50),
                    location VARCHAR(100),
                    category VARCHAR(50)
                );

                CREATE TABLE IF NOT EXISTS disease_library (
                    id VARCHAR(64) PRIMARY KEY,
                    crop_name VARCHAR(50),
                    disease_name VARCHAR(150),
                    severity VARCHAR(20),
                    confidence_percent INT,
                    symptoms TEXT,
                    treatment TEXT,
                    pesticide_name VARCHAR(100),
                    dosage VARCHAR(100),
                    prevention_tips TEXT,
                    image_url TEXT,
                    icon VARCHAR(20)
                );

                CREATE TABLE IF NOT EXISTS soil_health (
                    id VARCHAR(64) PRIMARY KEY,
                    parcel_name VARCHAR(100),
                    soil_type VARCHAR(100),
                    ph DOUBLE,
                    ph_status VARCHAR(50),
                    nitrogen_kg_ha DOUBLE,
                    nitrogen_status VARCHAR(50),
                    phosphorus_kg_ha DOUBLE,
                    phosphorus_status VARCHAR(50),
                    potassium_kg_ha DOUBLE,
                    potassium_status VARCHAR(50),
                    organic_carbon_percent DOUBLE,
                    organic_carbon_status VARCHAR(50),
                    electrical_conductivity DOUBLE,
                    recommendation TEXT,
                    sample_date VARCHAR(50),
                    lab_name VARCHAR(100),
                    card_number VARCHAR(100)
                );

                CREATE TABLE IF NOT EXISTS soil_test_labs (
                    id VARCHAR(64) PRIMARY KEY,
                    name VARCHAR(100),
                    address TEXT,
                    phone VARCHAR(50),
                    distance_km VARCHAR(50),
                    timings VARCHAR(100)
                );

                CREATE TABLE IF NOT EXISTS government_schemes (
                    id VARCHAR(64) PRIMARY KEY,
                    scheme_name VARCHAR(150),
                    ministry VARCHAR(150),
                    category VARCHAR(50),
                    benefit_summary TEXT,
                    eligibility TEXT,
                    how_to_apply TEXT,
                    deadline VARCHAR(100),
                    amount_or_benefit VARCHAR(100),
                    apply_url TEXT,
                    icon VARCHAR(20),
                    is_active TINYINT(1)
                );

                CREATE TABLE IF NOT EXISTS loan_products (
                    id VARCHAR(64) PRIMARY KEY,
                    loan_type VARCHAR(100),
                    bank_name VARCHAR(100),
                    interest_rate_percent DOUBLE,
                    subvention_rate_percent DOUBLE,
                    max_amount_lakh DECIMAL(10,2),
                    max_tenure_months INT,
                    repayment_type VARCHAR(100),
                    documents_required TEXT,
                    features TEXT,
                    icon VARCHAR(20)
                );

                CREATE TABLE IF NOT EXISTS insurance_crops (
                    id VARCHAR(64) PRIMARY KEY,
                    crop_name VARCHAR(100),
                    season VARCHAR(50),
                    premium_rate_percent DOUBLE,
                    sum_insured_per_acre DECIMAL(10,2),
                    govt_subsidy_percent DOUBLE,
                    farmer_premium_per_acre DECIMAL(10,2),
                    coverage_details TEXT
                );

                CREATE TABLE IF NOT EXISTS spray_schedule (
                    id VARCHAR(64) PRIMARY KEY,
                    crop_name VARCHAR(50),
                    crop_stage VARCHAR(50),
                    stage_order INT,
                    pest_or_disease VARCHAR(150),
                    pesticide_name VARCHAR(150),
                    dosage_per_acre VARCHAR(150),
                    water_per_acre VARCHAR(100),
                    best_timing_window VARCHAR(150),
                    weather_note TEXT,
                    safety_precaution TEXT,
                    icon VARCHAR(20)
                );

                CREATE TABLE IF NOT EXISTS farm_expenses (
                    id VARCHAR(64) PRIMARY KEY,
                    date DATETIME,
                    category VARCHAR(50),
                    description TEXT,
                    amount DECIMAL(10,2),
                    transaction_type VARCHAR(20),
                    parcel_name VARCHAR(100),
                    icon VARCHAR(20),
                    user_id VARCHAR(64)
                );

                CREATE TABLE IF NOT EXISTS app_settings (
                    id INT PRIMARY KEY DEFAULT 1,
                    app_name VARCHAR(100),
                    app_tagline VARCHAR(255),
                    app_logo_url TEXT,
                    org_name VARCHAR(255),
                    office_address TEXT,
                    contact_phone VARCHAR(50),
                    help_desk_number VARCHAR(50),
                    support_email VARCHAR(100),
                    website_url VARCHAR(100),
                    gst_number VARCHAR(50),
                    default_currency VARCHAR(20),
                    default_language VARCHAR(10),
                    enable_registration TINYINT(1) DEFAULT 1,
                    enable_sms_notifications TINYINT(1) DEFAULT 1,
                    updated_at DATETIME
                );
            ";

            using var cmd = new MySqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task SeedInitialDataAsync(MySqlConnection conn)
        {
            // 1. Tractors
            var checkCountCmd = new MySqlCommand("SELECT COUNT(*) FROM tractors", conn);
            var count = Convert.ToInt32(await checkCountCmd.ExecuteScalarAsync());

            if (count == 0)
            {
                var seedTractorsSql = @"
                    INSERT INTO tractors (id, name, brand, horse_power, drive_type, hourly_rate, daily_rate, acre_rate, location, owner_name, owner_phone, rating, total_rentals, has_driver, image_url, category, features, description, is_available)
                    VALUES 
                    ('tr-1', 'Mahindra 575 DI SP Plus', 'Mahindra', 47, '2WD', 850.00, 5500.00, 1200.00, 'Mandla, MP (3.2 km away)', 'Rajesh Sharma', '+919826123456', 4.9, 42, 1, 'https://images.unsplash.com/photo-1592982537447-7440770cbfc9?auto=format&fit=crop&w=600&q=80', 'Tractor', 'High Torque, Low Fuel Burn, Hydro Braking', 'Powerful 47 HP tractor perfect for heavy tilling, subsoiling, and rotavator operations.', 1),
                    ('tr-2', 'John Deere 5050 D', 'John Deere', 50, '4WD', 950.00, 6200.00, 1400.00, 'Bichhiya, Mandla (6.5 km away)', 'Suresh Patel', '+919425187654', 4.8, 38, 1, 'https://images.unsplash.com/photo-1544161515-4ab6ce6db874?auto=format&fit=crop&w=600&q=80', 'Tractor', 'Power Steering, Heavy Tilling Hitch, Dual Clutch', 'Premium 50 HP 4-Wheel Drive tractor designed for tough muddy conditions.', 1),
                    ('tr-3', 'Swaraj 744 FE', 'Swaraj', 48, '2WD', 800.00, 5200.00, 1150.00, 'Nainpur, Mandla (8.1 km away)', 'Ramesh Kumar', '+919753112233', 4.7, 56, 1, 'https://images.unsplash.com/photo-1500382017468-9049fed747ef?auto=format&fit=crop&w=600&q=80', 'Tractor', 'Smooth Gear Shift, Oil Immersed Brakes', 'Robust Indian classic 48 HP tractor suitable for all farm implements.', 1),
                    ('tr-4', 'Shaktiman Rotavator 7-Feet', 'Shaktiman', 45, 'Rotary', 450.00, 3000.00, 700.00, 'Mandla Market Yard', 'Amit Verma', '+919981445566', 4.9, 61, 0, 'https://images.unsplash.com/photo-1595246140625-573b715d11dc?auto=format&fit=crop&w=600&q=80', 'Rotavator', 'Heavy Duty Gear Drive, Multi Speed', 'High efficiency rotary tiller for instant seed bed preparation.', 1),
                    ('tr-5', 'Combine Harvester 9-Feet', 'Preet', 75, 'Track', 1800.00, 12000.00, 2200.00, 'Mandla Region', 'Venkatesh Rao', '+919300998877', 4.9, 19, 1, 'https://images.unsplash.com/photo-1574943320219-553eb213f72d?auto=format&fit=crop&w=600&q=80', 'Harvester', 'Grains Threshing, Straw Chopper Attachment', 'Self-propelled track harvester for fast wheat and paddy harvesting.', 1),
                    ('tr-6', 'Cultivator 9-Tyne Heavy Duty', 'Fieldking', 40, 'Rigid', 350.00, 2200.00, 500.00, 'Bijadandi, Mandla', 'Dinesh Sahu', '+919893001122', 4.7, 28, 0, 'https://images.unsplash.com/photo-1500382017468-9049fed747ef?auto=format&fit=crop&w=600&q=80', 'Cultivator', 'High Clearance, Spring Loaded Tynes', 'Deep soil loosening cultivator.', 1);
                ";
                using var cmdTractors = new MySqlCommand(seedTractorsSql, conn);
                await cmdTractors.ExecuteNonQueryAsync();
            }

            // 2. Mandi Prices
            var checkMandiCmd = new MySqlCommand("SELECT COUNT(*) FROM mandi_prices", conn);
            var mandiCount = Convert.ToInt32(await checkMandiCmd.ExecuteScalarAsync());

            if (mandiCount == 0)
            {
                var seedMandiSql = @"
                    INSERT INTO mandi_prices (id, commodity, market_name, district, state, min_price, max_price, modal_price, trend, price_change, date)
                    VALUES 
                    ('mp-1', 'Wheat (Lok-1)', 'Mandla Mandi', 'Mandla', 'Madhya Pradesh', 2250.00, 2680.00, 2520.00, 'Up', 45.00, NOW()),
                    ('mp-2', 'Paddy (Dhan Common)', 'Mandla Mandi', 'Mandla', 'Madhya Pradesh', 2180.00, 2450.00, 2300.00, 'Up', 30.00, NOW()),
                    ('mp-3', 'Soybean (Yellow)', 'Jabalpur Mandi', 'Jabalpur', 'Madhya Pradesh', 4400.00, 4920.00, 4750.00, 'Stable', 0.00, NOW()),
                    ('mp-4', 'Chana (Gram)', 'Mandla Mandi', 'Mandla', 'Madhya Pradesh', 5200.00, 5800.00, 5550.00, 'Up', 80.00, NOW()),
                    ('mp-5', 'Mustard (Sarson)', 'Seoni Mandi', 'Seoni', 'Madhya Pradesh', 5100.00, 5650.00, 5400.00, 'Down', -25.00, NOW());
                ";
                using var cmdMandi = new MySqlCommand(seedMandiSql, conn);
                await cmdMandi.ExecuteNonQueryAsync();
            }

            // 3. Crop Advisories
            var checkAdvCmd = new MySqlCommand("SELECT COUNT(*) FROM crop_advisories", conn);
            var advCount = Convert.ToInt32(await checkAdvCmd.ExecuteScalarAsync());

            if (advCount == 0)
            {
                var seedAdvSql = @"
                    INSERT INTO crop_advisories (id, crop_name, crop_stage, category, title, description, recommended_action, severity, posted_date)
                    VALUES 
                    ('ca-1', 'Wheat', 'Flowering Stage', 'Pest Alert', 'Aphid Threat Warning in Humid Weather', 'Aphids suck sap from ears during cloudy weather leading to yield loss.', 'Spray Imidacloprid 17.8% SL @ 50ml in 150 liters water per acre after 3 PM.', 'High', NOW()),
                    ('ca-2', 'Wheat', 'Vegetative Stage', 'Fertilizer', 'Top Dressing Second Dose of Urea', 'Ensure adequate moisture before applying nitrogen fertilizer.', 'Apply 45kg Urea per acre followed by light irrigation within 24 hours.', 'Medium', NOW()),
                    ('ca-3', 'Paddy', 'Nursery Preparation', 'Irrigation', 'Water Management in Seedling Bed', 'Maintain 2-3 cm standing water level to facilitate root establishment.', 'Drain field excess water before applying weedicide.', 'Low', NOW());
                ";
                using var cmdAdv = new MySqlCommand(seedAdvSql, conn);
                await cmdAdv.ExecuteNonQueryAsync();
            }

            // 4. Helplines
            var checkHelpCmd = new MySqlCommand("SELECT COUNT(*) FROM helplines", conn);
            if (Convert.ToInt32(await checkHelpCmd.ExecuteScalarAsync()) == 0)
            {
                var seedHelpSql = @"
                    INSERT INTO helplines (id, name, role, phone, location, category) VALUES
                    ('h-1', 'Kisan Call Center (Toll-Free)', 'Agri Expert Advice', '1800-180-1551', 'All India', 'Government Helpline'),
                    ('h-2', 'District Agriculture Office', 'Subsidy & Fertilizer Officer', '07642-220145', 'Mandla District', 'Local Officer'),
                    ('h-3', 'Krishi Vigyan Kendra (KVK)', 'Crop Scientist', '+91 94251 99887', 'Mandla MP', 'Scientist');
                ";
                using var cmdHelp = new MySqlCommand(seedHelpSql, conn);
                await cmdHelp.ExecuteNonQueryAsync();
            }

            // 5. Disease Library
            var checkDisCmd = new MySqlCommand("SELECT COUNT(*) FROM disease_library", conn);
            if (Convert.ToInt32(await checkDisCmd.ExecuteScalarAsync()) == 0)
            {
                var seedDisSql = @"
                    INSERT INTO disease_library (id, crop_name, disease_name, severity, confidence_percent, symptoms, treatment, pesticide_name, dosage, prevention_tips, image_url, icon) VALUES
                    ('d-1', 'Wheat', 'Yellow Rust (Puccinia striiformis)', 'High', 92, 'Yellow-orange stripe-like pustules on leaves running parallel to leaf veins. Leaves turn yellow and dry prematurely.', 'Spray Propiconazole 25% EC @ 1ml/litre water immediately. Repeat after 15 days if needed.', 'Propiconazole 25% EC (Tilt)', '1 ml per litre of water, 200L spray per acre', 'Use resistant varieties like HD-2967 or PBW-343. Avoid late sowing.', 'https://images.unsplash.com/photo-1574323347407-f5e1ad6d020b?auto=format&fit=crop&w=400&q=80', '🟡'),
                    ('d-2', 'Wheat', 'Aphid Infestation (Sitobion avenae)', 'Medium', 88, 'Colonies of small green insects on ears and flag leaves. Honeydew secretion causes sooty mold. Stunted grain filling.', 'Spray Imidacloprid 17.8% SL @ 50ml per acre in 150L water. Best spray time: after 3 PM.', 'Imidacloprid 17.8% SL', '50 ml per acre in 150L water', 'Avoid excessive nitrogen. Monitor from January onwards. Natural predators like ladybird beetles help.', 'https://images.unsplash.com/photo-1530836369250-ef72a3f5cda8?auto=format&fit=crop&w=400&q=80', '🐛'),
                    ('d-3', 'Paddy', 'Blast Disease (Magnaporthe oryzae)', 'Critical', 95, 'Spindle-shaped lesions with grey center and brown margins on leaves. Neck blast causes panicle breakage.', 'Spray Tricyclazole 75% WP @ 0.6g/litre or Isoprothiolane 40% EC @ 1.5ml/litre.', 'Tricyclazole 75% WP (Beam)', '0.6g per litre, 200L spray per acre', 'Avoid excess nitrogen. Use resistant varieties. Maintain proper spacing.', 'https://images.unsplash.com/photo-1536054953991-889e37e58ba5?auto=format&fit=crop&w=400&q=80', '🍂'),
                    ('d-4', 'Soybean', 'Yellow Mosaic Virus (MYMV)', 'High', 90, 'Bright yellow mosaic pattern on leaves. Reduced pod formation. Plants stunted with curled leaves.', 'Remove infected plants. Control whitefly vector by spraying Thiamethoxam 25% WG @ 100g/acre.', 'Thiamethoxam 25% WG (Actara)', '100g per acre in 200L water', 'Use MYMV-resistant varieties like JS-9560 or JS-335. Early sowing before June 25.', 'https://images.unsplash.com/photo-1595855759920-86582396756a?auto=format&fit=crop&w=400&q=80', '🟨'),
                    ('d-5', 'Cotton', 'Pink Bollworm (Pectinophora gossypiella)', 'Critical', 87, 'Rosette flowers, double seeds fused together, pink larvae inside open bolls. Significant yield and fiber quality loss.', 'Install pheromone traps @ 5/acre. Spray Profenophos 50% EC @ 2ml/litre for heavy infestation.', 'Profenophos 50% EC', '2 ml per litre, 200L per acre', 'Timely picking of open bolls. Destroy crop residue after harvest. Use Bt cotton varieties.', 'https://images.unsplash.com/photo-1605000797499-95a51c5269ae?auto=format&fit=crop&w=400&q=80', '🐛'),
                    ('d-6', 'Chana', 'Wilt (Fusarium oxysporum)', 'High', 85, 'Sudden wilting and drying of plants. Root shows brown discoloration when cut. Usually appears in patches.', 'Seed treatment with Trichoderma viride @ 4g/kg seed. Apply Carbendazim 50% WP drench.', 'Carbendazim 50% WP (Bavistin)', '2g per litre as soil drench', 'Crop rotation with cereals. Use wilt-resistant varieties like JG-62, JG-74.', 'https://images.unsplash.com/photo-1515150144380-bca9f1650ed9?auto=format&fit=crop&w=400&q=80', '🥀');
                ";
                using var cmdDis = new MySqlCommand(seedDisSql, conn);
                await cmdDis.ExecuteNonQueryAsync();
            }

            // 6. Government Schemes
            var checkSchCmd = new MySqlCommand("SELECT COUNT(*) FROM government_schemes", conn);
            if (Convert.ToInt32(await checkSchCmd.ExecuteScalarAsync()) == 0)
            {
                var seedSchSql = @"
                    INSERT INTO government_schemes (id, scheme_name, ministry, category, benefit_summary, eligibility, how_to_apply, deadline, amount_or_benefit, apply_url, icon, is_active) VALUES
                    ('gs-1', 'PM-Kisan Samman Nidhi', 'Ministry of Agriculture', 'Income Support', '₹6,000/year directly to farmer bank account in 3 installments of ₹2,000 each.', 'All landholding farmer families with cultivable land. Aadhaar-linked bank account required.', 'Apply online at pmkisan.gov.in or visit nearest CSC center with Aadhaar and land records.', 'Open (Rolling)', '₹6,000/year', 'https://pmkisan.gov.in', '💰', 1),
                    ('gs-2', 'Pradhan Mantri Fasal Bima Yojana (PMFBY)', 'Ministry of Agriculture', 'Insurance', 'Crop insurance at just 2% premium for Kharif, 1.5% for Rabi. Government pays remaining premium.', 'All farmers growing notified crops in notified areas. Both loanee and non-loanee farmers.', 'Apply through bank, CSC, or pmfby.gov.in before sowing season deadline.', 'Kharif: 31 Jul | Rabi: 31 Dec', 'Full sum insured coverage', 'https://pmfby.gov.in', '🛡️', 1),
                    ('gs-3', 'Kisan Credit Card (KCC)', 'Ministry of Finance', 'Credit', 'Short-term crop loan up to ₹3 Lakh at 4% interest (with subvention). Flexible repayment.', 'All farmers, tenant farmers, sharecroppers, SHGs. Land records or tenant agreement required.', 'Apply at nearest bank branch (SBI, PNB, Co-op Bank) with land papers and Aadhaar.', 'Open (Anytime)', 'Up to ₹3 Lakh @ 4%', '#', '💳', 1),
                    ('gs-4', 'Sub-Mission on Agri Mechanization (SMAM)', 'Ministry of Agriculture', 'Equipment', '40-50% subsidy on purchase of tractors, rotavators, harvesters, and farm implements.', 'Small and marginal farmers. SC/ST/Women farmers get up to 50% subsidy.', 'Apply online at agrimachinery.nic.in. Upload Aadhaar, land records, bank details.', 'Open (Subject to budget)', '40-50% Subsidy', 'https://agrimachinery.nic.in', '🚜', 1),
                    ('gs-5', 'Soil Health Card Scheme', 'Ministry of Agriculture', 'Subsidy', 'Free soil testing and printed health card with crop-wise fertilizer recommendations.', 'All farmers. Soil samples collected by agriculture department every 2 years.', 'Contact nearest KVK or District Agriculture Office for free soil sample collection.', 'Ongoing', 'Free Soil Test', 'https://soilhealth.dac.gov.in', '🧪', 1),
                    ('gs-6', 'e-NAM (National Agriculture Market)', 'Ministry of Agriculture', 'Subsidy', 'Online trading platform connecting mandis. Transparent price discovery and direct payment to farmers.', 'All farmers selling produce at registered APMC mandis. Aadhaar and bank account required.', 'Register at enam.gov.in or through local mandi office. Link bank account for payments.', 'Open', 'Better Mandi Prices', 'https://enam.gov.in', '📊', 1),
                    ('gs-7', 'PM-KUSUM (Solar Pump Scheme)', 'Ministry of New & Renewable Energy', 'Subsidy', '60% subsidy on solar water pumps (2HP-10HP). Earn by selling surplus solar power to grid.', 'Farmers with irrigation needs. Priority for areas with unreliable grid power.', 'Apply through state DISCOM or mnre.gov.in portal. Submit land and borewell documents.', 'Open (State-wise)', '60% Subsidy on Solar Pumps', 'https://mnre.gov.in', '☀️', 1);
                ";
                using var cmdSch = new MySqlCommand(seedSchSql, conn);
                await cmdSch.ExecuteNonQueryAsync();
            }

            // 7. Loan Products
            var checkLoanCmd = new MySqlCommand("SELECT COUNT(*) FROM loan_products", conn);
            if (Convert.ToInt32(await checkLoanCmd.ExecuteScalarAsync()) == 0)
            {
                var seedLoanSql = @"
                    INSERT INTO loan_products (id, loan_type, bank_name, interest_rate_percent, subvention_rate_percent, max_amount_lakh, max_tenure_months, repayment_type, documents_required, features, icon) VALUES
                    ('l-1', 'Kisan Credit Card (KCC)', 'State Bank of India', 7.0, 3.0, 3.00, 12, 'Lump Sum at Harvest', 'Aadhaar Card, Land Records (Khasra/B1), Passport Photo, Bank Passbook', 'No collateral up to ₹1.6L • ATM withdrawal • Crop insurance auto-bundled', '💳'),
                    ('l-2', 'Agri Term Loan', 'Punjab National Bank', 8.5, 1.0, 10.00, 60, 'Monthly EMI', 'Aadhaar, PAN Card, Land Documents, Project Report, 2 Passport Photos, Income Proof', 'For drip irrigation, dairy, poultry, land development • Moratorium period available', '🏦'),
                    ('l-3', 'Farm Mechanization Loan', 'Bank of India', 9.0, 0.0, 15.00, 84, 'Monthly EMI', 'Aadhaar, Land Records, Quotation of Equipment, Bank Statement (6 months)', 'For tractor, harvester, rotavator purchase • Up to 85% financing • Combine with SMAM subsidy', '🚜'),
                    ('l-4', 'Kisan Credit Card (KCC)', 'District Co-op Bank, Mandla', 7.0, 3.0, 1.60, 12, 'Lump Sum at Harvest', 'Aadhaar, Ration Card, Khasra/B1, Society Membership', 'Zero processing fee • Local branch access • Quick 7-day approval', '🏘️');
                ";
                using var cmdLoan = new MySqlCommand(seedLoanSql, conn);
                await cmdLoan.ExecuteNonQueryAsync();
            }

            // 8. Insurance Crops
            var checkInsCmd = new MySqlCommand("SELECT COUNT(*) FROM insurance_crops", conn);
            if (Convert.ToInt32(await checkInsCmd.ExecuteScalarAsync()) == 0)
            {
                var seedInsSql = @"
                    INSERT INTO insurance_crops (id, crop_name, season, premium_rate_percent, sum_insured_per_acre, govt_subsidy_percent, farmer_premium_per_acre, coverage_details) VALUES
                    ('ic-1', 'Paddy (Rice)', 'Kharif', 2.0, 32000.00, 96.88, 640.00, 'Sowing failure, mid-season crop loss, post-harvest losses up to 14 days'),
                    ('ic-2', 'Soybean', 'Kharif', 2.0, 28000.00, 95.50, 560.00, 'Prevented sowing, standing crop loss, localized calamities'),
                    ('ic-3', 'Maize', 'Kharif', 2.0, 22000.00, 94.00, 440.00, 'Drought, flood, hailstorm, pest/disease attack, fire'),
                    ('ic-4', 'Cotton', 'Kharif', 5.0, 45000.00, 90.00, 2250.00, 'All weather perils, pest/disease, prevented sowing'),
                    ('ic-5', 'Wheat', 'Rabi', 1.5, 35000.00, 97.14, 525.00, 'Frost, hailstorm, unseasonal rain, flood, drought'),
                    ('ic-6', 'Chana (Gram)', 'Rabi', 1.5, 25000.00, 96.00, 375.00, 'All weather and biological perils, post-harvest loss'),
                    ('ic-7', 'Mustard', 'Rabi', 1.5, 30000.00, 96.67, 450.00, 'Frost, hailstorm, unseasonal rain, aphid attack');
                ";
                using var cmdIns = new MySqlCommand(seedInsSql, conn);
                await cmdIns.ExecuteNonQueryAsync();
            }

            // 9. Spray Schedule
            var checkSprayCmd = new MySqlCommand("SELECT COUNT(*) FROM spray_schedule", conn);
            if (Convert.ToInt32(await checkSprayCmd.ExecuteScalarAsync()) == 0)
            {
                var seedSpraySql = @"
                    INSERT INTO spray_schedule (id, crop_name, crop_stage, stage_order, pest_or_disease, pesticide_name, dosage_per_acre, water_per_acre, best_timing_window, weather_note, safety_precaution, icon) VALUES
                    ('sp-1', 'Wheat', 'Sowing', 1, 'Termite & Seed-borne diseases', 'Chlorpyriphos 20% EC + Thiram 75% WP', 'Seed treatment: 5ml Chlorpyriphos + 3g Thiram per kg seed', 'Seed coating', 'Before sowing', 'Treat seeds 24 hours before sowing for best absorption', 'Wear gloves. Do not eat/drink while treating seeds.', '🌱'),
                    ('sp-2', 'Wheat', 'Vegetative', 2, 'Broadleaf Weeds (Bathua, Satyanashi)', '2,4-D Sodium Salt 80% WP', '250g per acre in 200L water', '200 Litres', '25-35 Days After Sowing (DAS)', 'Spray on calm, sunny mornings. Avoid if rain expected within 6 hours.', 'Keep away from pulses and vegetable crops. Use flat fan nozzle.', '🌿'),
                    ('sp-3', 'Wheat', 'Vegetative', 2, 'Grassy Weeds (Phalaris, Wild Oat)', 'Clodinafop-propargyl 15% WP (Topik)', '160g per acre in 200L water', '200 Litres', '30-35 Days After Sowing', 'Soil should have adequate moisture for best results', 'Do not mix with 2,4-D. Apply separately.', '🌾'),
                    ('sp-4', 'Wheat', 'Flowering', 3, 'Yellow Rust (Stripe Rust)', 'Propiconazole 25% EC (Tilt)', '200ml per acre in 200L water', '200 Litres', 'At first appearance of yellow pustules (Jan-Feb)', 'Spray on dry day. Avoid if temperature > 35°C.', 'Use protective mask. Wash hands thoroughly after spraying.', '🟡'),
                    ('sp-5', 'Wheat', 'Flowering', 3, 'Aphid Infestation', 'Imidacloprid 17.8% SL (Confidor)', '50ml per acre in 150L water', '150 Litres', 'When 10-15 aphids per ear head seen (Feb-Mar)', 'Best spray time: After 3 PM when bees are less active', 'Toxic to bees. Never spray during morning flowering hours.', '🐛'),
                    ('sp-6', 'Wheat', 'Maturity', 4, 'Grain Storage Pests (post-harvest)', 'Aluminium Phosphide tablets (Celphos)', '3 tablets per tonne of stored grain', 'Fumigation', 'After harvesting and threshing, before storage', 'Seal storage godown completely for 7 days during fumigation', 'HIGHLY TOXIC gas. Only trained personnel should handle. Keep away from living areas.', '🏭');
                ";
                using var cmdSpray = new MySqlCommand(seedSpraySql, conn);
                await cmdSpray.ExecuteNonQueryAsync();
            }
        }

        public async Task<List<TractorItem>> GetTractorsAsync()
        {
            var list = new List<TractorItem>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM tractors WHERE is_available = 1 ORDER BY rating DESC";
                using var cmd = new MySqlCommand(sql, conn);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new TractorItem
                    {
                        Id = rdr.GetString("id"),
                        Name = rdr.GetString("name"),
                        Brand = rdr.GetString("brand"),
                        HorsePower = rdr.GetInt32("horse_power"),
                        DriveType = rdr.GetString("drive_type"),
                        HourlyRate = rdr.GetDecimal("hourly_rate"),
                        DailyRate = rdr.GetDecimal("daily_rate"),
                        AcreRate = rdr.GetDecimal("acre_rate"),
                        Location = rdr.GetString("location"),
                        OwnerName = rdr.GetString("owner_name"),
                        OwnerPhone = rdr.GetString("owner_phone"),
                        Rating = rdr.GetDouble("rating"),
                        TotalRentals = rdr.GetInt32("total_rentals"),
                        HasDriver = rdr.GetBoolean("has_driver"),
                        ImageUrl = rdr.GetString("image_url"),
                        Category = rdr.GetString("category"),
                        Features = rdr.GetString("features"),
                        Description = rdr.GetString("description"),
                        IsAvailable = rdr.GetBoolean("is_available")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<bool> SaveBookingAsync(RentalBooking booking)
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = @"
                    INSERT INTO bookings (id, booking_number, user_id, tractor_id, tractor_name, tractor_brand, parcel_id, parcel_name, start_date, end_date, hours_requested, total_amount, include_driver, status, payment_method, payment_status, delivery_location, created_at)
                    VALUES (@id, @bookingNumber, @userId, @tractorId, @tractorName, @tractorBrand, @parcelId, @parcelName, @startDate, @endDate, @hours, @total, @driver, @status, @method, @payStatus, @loc, @created);
                ";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@id", booking.Id);
                cmd.Parameters.AddWithValue("@bookingNumber", booking.BookingNumber);
                cmd.Parameters.AddWithValue("@userId", booking.UserId);
                cmd.Parameters.AddWithValue("@tractorId", booking.TractorId);
                cmd.Parameters.AddWithValue("@tractorName", booking.TractorName);
                cmd.Parameters.AddWithValue("@tractorBrand", booking.TractorBrand);
                cmd.Parameters.AddWithValue("@parcelId", booking.ParcelId);
                cmd.Parameters.AddWithValue("@parcelName", booking.ParcelName);
                cmd.Parameters.AddWithValue("@startDate", booking.StartDate);
                cmd.Parameters.AddWithValue("@endDate", booking.EndDate);
                cmd.Parameters.AddWithValue("@hours", booking.HoursRequested);
                cmd.Parameters.AddWithValue("@total", booking.TotalAmount);
                cmd.Parameters.AddWithValue("@driver", booking.IncludeDriver);
                cmd.Parameters.AddWithValue("@status", booking.Status);
                cmd.Parameters.AddWithValue("@method", booking.PaymentMethod);
                cmd.Parameters.AddWithValue("@payStatus", booking.PaymentStatus);
                cmd.Parameters.AddWithValue("@loc", booking.DeliveryLocation);
                cmd.Parameters.AddWithValue("@created", booking.CreatedAt);

                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public async Task<List<RentalBooking>> GetUserBookingsAsync(string userId)
        {
            var list = new List<RentalBooking>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM bookings WHERE user_id = @userId OR @userId = '' ORDER BY created_at DESC";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@userId", userId);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new RentalBooking
                    {
                        Id = rdr.GetString("id"),
                        BookingNumber = rdr.GetString("booking_number"),
                        UserId = rdr.GetString("user_id"),
                        TractorId = rdr.GetString("tractor_id"),
                        TractorName = rdr.GetString("tractor_name"),
                        TractorBrand = rdr.GetString("tractor_brand"),
                        ParcelId = rdr.GetString("parcel_id"),
                        ParcelName = rdr.GetString("parcel_name"),
                        StartDate = rdr.GetDateTime("start_date"),
                        EndDate = rdr.GetDateTime("end_date"),
                        HoursRequested = rdr.GetInt32("hours_requested"),
                        TotalAmount = rdr.GetDecimal("total_amount"),
                        IncludeDriver = rdr.GetBoolean("include_driver"),
                        Status = rdr.GetString("status"),
                        PaymentMethod = rdr.GetString("payment_method"),
                        PaymentStatus = rdr.GetString("payment_status"),
                        DeliveryLocation = rdr.GetString("delivery_location"),
                        CreatedAt = rdr.GetDateTime("created_at")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<List<MandiPriceItem>> GetMandiPricesAsync()
        {
            var list = new List<MandiPriceItem>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM mandi_prices ORDER BY commodity ASC";
                using var cmd = new MySqlCommand(sql, conn);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new MandiPriceItem
                    {
                        Id = rdr.GetString("id"),
                        Commodity = rdr.GetString("commodity"),
                        MarketName = rdr.GetString("market_name"),
                        District = rdr.GetString("district"),
                        State = rdr.GetString("state"),
                        MinPricePerQuintal = rdr.GetDecimal("min_price"),
                        MaxPricePerQuintal = rdr.GetDecimal("max_price"),
                        ModalPricePerQuintal = rdr.GetDecimal("modal_price"),
                        Trend = rdr.GetString("trend"),
                        PriceChange = rdr.GetDecimal("price_change"),
                        Date = rdr.GetDateTime("date")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<List<CropAdvisoryItem>> GetCropAdvisoriesAsync()
        {
            var list = new List<CropAdvisoryItem>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM crop_advisories ORDER BY posted_date DESC";
                using var cmd = new MySqlCommand(sql, conn);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new CropAdvisoryItem
                    {
                        Id = rdr.GetString("id"),
                        CropName = rdr.GetString("crop_name"),
                        CropStage = rdr.GetString("crop_stage"),
                        Category = rdr.GetString("category"),
                        Title = rdr.GetString("title"),
                        Description = rdr.GetString("description"),
                        RecommendedAction = rdr.GetString("recommended_action"),
                        Severity = rdr.GetString("severity"),
                        PostedDate = rdr.GetDateTime("posted_date")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<List<GovernmentScheme>> GetGovernmentSchemesAsync()
        {
            var list = new List<GovernmentScheme>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM government_schemes ORDER BY id ASC";
                using var cmd = new MySqlCommand(sql, conn);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new GovernmentScheme
                    {
                        Id = rdr.GetString("id"),
                        SchemeName = rdr.GetString("scheme_name"),
                        Ministry = rdr.GetString("ministry"),
                        Category = rdr.GetString("category"),
                        BenefitSummary = rdr.GetString("benefit_summary"),
                        Eligibility = rdr.GetString("eligibility"),
                        HowToApply = rdr.GetString("how_to_apply"),
                        Deadline = rdr.GetString("deadline"),
                        AmountOrBenefit = rdr.GetString("amount_or_benefit"),
                        ApplyUrl = rdr.GetString("apply_url"),
                        Icon = rdr.GetString("icon"),
                        IsActive = rdr.GetBoolean("is_active")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<List<DiseaseDetectionResult>> GetDiseaseLibraryAsync()
        {
            var list = new List<DiseaseDetectionResult>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM disease_library ORDER BY crop_name ASC";
                using var cmd = new MySqlCommand(sql, conn);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new DiseaseDetectionResult
                    {
                        Id = rdr.GetString("id"),
                        CropName = rdr.GetString("crop_name"),
                        DiseaseName = rdr.GetString("disease_name"),
                        Severity = rdr.GetString("severity"),
                        ConfidencePercent = rdr.GetInt32("confidence_percent"),
                        Symptoms = rdr.GetString("symptoms"),
                        Treatment = rdr.GetString("treatment"),
                        PesticideName = rdr.GetString("pesticide_name"),
                        Dosage = rdr.GetString("dosage"),
                        PreventionTips = rdr.GetString("prevention_tips"),
                        ImageUrl = rdr.GetString("image_url"),
                        Icon = rdr.GetString("icon")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<List<FarmExpenseItem>> GetFarmExpensesAsync(string userId)
        {
            var list = new List<FarmExpenseItem>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM farm_expenses WHERE user_id = @user ORDER BY date DESC";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@user", userId);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new FarmExpenseItem
                    {
                        Id = rdr.GetString("id"),
                        Date = rdr.GetDateTime("date"),
                        Category = rdr.GetString("category"),
                        Description = rdr.GetString("description"),
                        Amount = rdr.GetDecimal("amount"),
                        TransactionType = rdr.GetString("transaction_type"),
                        ParcelName = rdr.GetString("parcel_name"),
                        Icon = rdr.GetString("icon")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<List<UserProfile>> GetUsersAsync()
        {
            var list = new List<UserProfile>();
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM users ORDER BY created_at DESC";
                using var cmd = new MySqlCommand(sql, conn);
                using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    list.Add(new UserProfile
                    {
                        Id = rdr.GetString("id"),
                        PhoneNumber = rdr.IsDBNull(rdr.GetOrdinal("phone_number")) ? "" : rdr.GetString("phone_number"),
                        FullName = rdr.IsDBNull(rdr.GetOrdinal("full_name")) ? "" : rdr.GetString("full_name"),
                        Email = rdr.IsDBNull(rdr.GetOrdinal("email")) ? "" : rdr.GetString("email"),
                        Role = rdr.IsDBNull(rdr.GetOrdinal("role")) ? "Farmer" : rdr.GetString("role"),
                        PasswordHash = rdr.IsDBNull(rdr.GetOrdinal("password_hash")) ? "" : rdr.GetString("password_hash"),
                        IsActive = !rdr.IsDBNull(rdr.GetOrdinal("is_active")) && rdr.GetBoolean("is_active"),
                        SelectedLanguage = rdr.IsDBNull(rdr.GetOrdinal("selected_language")) ? "hi" : rdr.GetString("selected_language"),
                        SelectedState = rdr.IsDBNull(rdr.GetOrdinal("selected_state")) ? "Madhya Pradesh" : rdr.GetString("selected_state"),
                        SelectedDistrict = rdr.IsDBNull(rdr.GetOrdinal("selected_district")) ? "Mandla" : rdr.GetString("selected_district"),
                        ActiveParcelId = rdr.IsDBNull(rdr.GetOrdinal("active_parcel_id")) ? "p-1" : rdr.GetString("active_parcel_id"),
                        CreatedAt = rdr.IsDBNull(rdr.GetOrdinal("created_at")) ? DateTime.UtcNow : rdr.GetDateTime("created_at"),
                        LastLoginAt = rdr.IsDBNull(rdr.GetOrdinal("last_login_at")) ? null : rdr.GetDateTime("last_login_at")
                    });
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return list;
        }

        public async Task<UserProfile?> GetUserByPhoneOrEmailAsync(string identifier)
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT * FROM users WHERE phone_number = @id OR email = @id LIMIT 1";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@id", identifier.Trim());
                using var rdr = await cmd.ExecuteReaderAsync();
                if (await rdr.ReadAsync())
                {
                    return new UserProfile
                    {
                        Id = rdr.GetString("id"),
                        PhoneNumber = rdr.IsDBNull(rdr.GetOrdinal("phone_number")) ? "" : rdr.GetString("phone_number"),
                        FullName = rdr.IsDBNull(rdr.GetOrdinal("full_name")) ? "" : rdr.GetString("full_name"),
                        Email = rdr.IsDBNull(rdr.GetOrdinal("email")) ? "" : rdr.GetString("email"),
                        Role = rdr.IsDBNull(rdr.GetOrdinal("role")) ? "Farmer" : rdr.GetString("role"),
                        PasswordHash = rdr.IsDBNull(rdr.GetOrdinal("password_hash")) ? "" : rdr.GetString("password_hash"),
                        IsActive = !rdr.IsDBNull(rdr.GetOrdinal("is_active")) && rdr.GetBoolean("is_active"),
                        SelectedLanguage = rdr.IsDBNull(rdr.GetOrdinal("selected_language")) ? "hi" : rdr.GetString("selected_language"),
                        SelectedState = rdr.IsDBNull(rdr.GetOrdinal("selected_state")) ? "Madhya Pradesh" : rdr.GetString("selected_state"),
                        SelectedDistrict = rdr.IsDBNull(rdr.GetOrdinal("selected_district")) ? "Mandla" : rdr.GetString("selected_district"),
                        ActiveParcelId = rdr.IsDBNull(rdr.GetOrdinal("active_parcel_id")) ? "p-1" : rdr.GetString("active_parcel_id"),
                        CreatedAt = rdr.IsDBNull(rdr.GetOrdinal("created_at")) ? DateTime.UtcNow : rdr.GetDateTime("created_at"),
                        LastLoginAt = rdr.IsDBNull(rdr.GetOrdinal("last_login_at")) ? null : rdr.GetDateTime("last_login_at")
                    };
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            return null;
        }

        public async Task<bool> SaveUserAsync(UserProfile user)
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = @"
                    INSERT INTO users (id, phone_number, full_name, email, role, password_hash, is_active, selected_language, selected_state, selected_district, active_parcel_id, created_at, last_login_at)
                    VALUES (@id, @phone, @name, @email, @role, @pwd, @active, @lang, @state, @district, @parcel, @created, @login)
                    ON DUPLICATE KEY UPDATE
                        phone_number = VALUES(phone_number),
                        full_name = VALUES(full_name),
                        email = VALUES(email),
                        role = VALUES(role),
                        password_hash = VALUES(password_hash),
                        is_active = VALUES(is_active),
                        selected_language = VALUES(selected_language),
                        selected_state = VALUES(selected_state),
                        selected_district = VALUES(selected_district),
                        active_parcel_id = VALUES(active_parcel_id),
                        last_login_at = VALUES(last_login_at);
                ";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@id", user.Id);
                cmd.Parameters.AddWithValue("@phone", user.PhoneNumber);
                cmd.Parameters.AddWithValue("@name", user.FullName);
                cmd.Parameters.AddWithValue("@email", user.Email);
                cmd.Parameters.AddWithValue("@role", user.Role);
                cmd.Parameters.AddWithValue("@pwd", user.PasswordHash);
                cmd.Parameters.AddWithValue("@active", user.IsActive);
                cmd.Parameters.AddWithValue("@lang", user.SelectedLanguage);
                cmd.Parameters.AddWithValue("@state", user.SelectedState);
                cmd.Parameters.AddWithValue("@district", user.SelectedDistrict);
                cmd.Parameters.AddWithValue("@parcel", user.ActiveParcelId);
                cmd.Parameters.AddWithValue("@created", user.CreatedAt);
                cmd.Parameters.AddWithValue("@login", user.LastLoginAt.HasValue ? user.LastLoginAt.Value : (object)DBNull.Value);
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public async Task<bool> DeleteUserAsync(string id)
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "DELETE FROM users WHERE id = @id";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@id", id);
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public async Task<bool> SaveFarmExpenseAsync(FarmExpenseItem expense, string userId)
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = @"
                    INSERT INTO farm_expenses (id, date, category, description, amount, transaction_type, parcel_name, icon, user_id)
                    VALUES (@id, @date, @category, @description, @amount, @type, @parcel, @icon, @user);
                ";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@id", expense.Id);
                cmd.Parameters.AddWithValue("@date", expense.Date);
                cmd.Parameters.AddWithValue("@category", expense.Category);
                cmd.Parameters.AddWithValue("@description", expense.Description);
                cmd.Parameters.AddWithValue("@amount", expense.Amount);
                cmd.Parameters.AddWithValue("@type", expense.TransactionType);
                cmd.Parameters.AddWithValue("@parcel", expense.ParcelName);
                cmd.Parameters.AddWithValue("@icon", expense.Icon);
                cmd.Parameters.AddWithValue("@user", userId);
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public async Task<AppConfig?> GetAppSettingsAsync()
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = "SELECT app_name, app_tagline, app_logo_url, org_name, office_address, contact_phone, help_desk_number, support_email, website_url, gst_number, default_currency, default_language, enable_registration, enable_sms_notifications, updated_at FROM app_settings WHERE id = 1 LIMIT 1";
                using var cmd = new MySqlCommand(sql, conn);
                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    return new AppConfig
                    {
                        AppName = reader.GetString("app_name"),
                        AppTagline = reader.IsDBNull(reader.GetOrdinal("app_tagline")) ? "" : reader.GetString("app_tagline"),
                        AppLogoUrl = reader.IsDBNull(reader.GetOrdinal("app_logo_url")) ? "karshfarm_logo.svg" : reader.GetString("app_logo_url"),
                        OrganizationName = reader.IsDBNull(reader.GetOrdinal("org_name")) ? "" : reader.GetString("org_name"),
                        OfficeAddress = reader.IsDBNull(reader.GetOrdinal("office_address")) ? "" : reader.GetString("office_address"),
                        ContactPhone = reader.IsDBNull(reader.GetOrdinal("contact_phone")) ? "" : reader.GetString("contact_phone"),
                        HelpDeskNumber = reader.IsDBNull(reader.GetOrdinal("help_desk_number")) ? "" : reader.GetString("help_desk_number"),
                        SupportEmail = reader.IsDBNull(reader.GetOrdinal("support_email")) ? "" : reader.GetString("support_email"),
                        WebsiteUrl = reader.IsDBNull(reader.GetOrdinal("website_url")) ? "" : reader.GetString("website_url"),
                        GstNumber = reader.IsDBNull(reader.GetOrdinal("gst_number")) ? "" : reader.GetString("gst_number"),
                        DefaultCurrency = reader.IsDBNull(reader.GetOrdinal("default_currency")) ? "INR (₹)" : reader.GetString("default_currency"),
                        DefaultLanguage = reader.IsDBNull(reader.GetOrdinal("default_language")) ? "en" : reader.GetString("default_language"),
                        EnableUserRegistration = reader.GetBoolean("enable_registration"),
                        EnableSmsNotifications = reader.GetBoolean("enable_sms_notifications"),
                        UpdatedAt = reader.GetDateTime("updated_at")
                    };
                }
                return null;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return null;
            }
        }

        public async Task<bool> SaveAppSettingsAsync(AppConfig config)
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                var sql = @"
                    INSERT INTO app_settings (id, app_name, app_tagline, app_logo_url, org_name, office_address, contact_phone, help_desk_number, support_email, website_url, gst_number, default_currency, default_language, enable_registration, enable_sms_notifications, updated_at)
                    VALUES (1, @name, @tagline, @logo, @org, @addr, @phone, @help, @email, @web, @gst, @curr, @lang, @reg, @sms, NOW())
                    ON DUPLICATE KEY UPDATE
                        app_name = @name,
                        app_tagline = @tagline,
                        app_logo_url = @logo,
                        org_name = @org,
                        office_address = @addr,
                        contact_phone = @phone,
                        help_desk_number = @help,
                        support_email = @email,
                        website_url = @web,
                        gst_number = @gst,
                        default_currency = @curr,
                        default_language = @lang,
                        enable_registration = @reg,
                        enable_sms_notifications = @sms,
                        updated_at = NOW();
                ";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@name", config.AppName);
                cmd.Parameters.AddWithValue("@tagline", config.AppTagline);
                cmd.Parameters.AddWithValue("@logo", config.AppLogoUrl);
                cmd.Parameters.AddWithValue("@org", config.OrganizationName);
                cmd.Parameters.AddWithValue("@addr", config.OfficeAddress);
                cmd.Parameters.AddWithValue("@phone", config.ContactPhone);
                cmd.Parameters.AddWithValue("@help", config.HelpDeskNumber);
                cmd.Parameters.AddWithValue("@email", config.SupportEmail);
                cmd.Parameters.AddWithValue("@web", config.WebsiteUrl);
                cmd.Parameters.AddWithValue("@gst", config.GstNumber);
                cmd.Parameters.AddWithValue("@curr", config.DefaultCurrency);
                cmd.Parameters.AddWithValue("@lang", config.DefaultLanguage);
                cmd.Parameters.AddWithValue("@reg", config.EnableUserRegistration);
                cmd.Parameters.AddWithValue("@sms", config.EnableSmsNotifications);
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        // ---- fields, tasks and machines that people add -------------------------------------------------------
        private async Task<bool> RunAsync(string sql, params (string Name, object? Value)[] values)
        {
            try
            {
                using var conn = new MySqlConnection(_connectionString);
                await conn.OpenAsync();
                using var cmd = new MySqlCommand(sql, conn);
                foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value);
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public async Task<List<LandParcel>> GetParcelsAsync(string userId)
        {
            var list = new List<LandParcel>();
            using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();
            using var cmd = new MySqlCommand("SELECT * FROM land_parcels WHERE user_id = @user ORDER BY is_primary DESC, parcel_name", conn);
            cmd.Parameters.AddWithValue("@user", userId);
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new LandParcel { Id = r.GetString("id"), UserId = userId, ParcelName = r.GetString("parcel_name"), AreaSize = r.GetDouble("area_size"), Unit = r.GetString("unit"), Village = r.GetString("village"), District = r.GetString("district"), State = r.GetString("state"), SoilType = r.GetString("soil_type"), PrimaryCrop = r.GetString("primary_crop"), IsPrimary = r.GetBoolean("is_primary") });
            return list;
        }

        public Task<bool> SaveParcelAsync(LandParcel p, string userId) => RunAsync(@"INSERT INTO land_parcels (id, user_id, parcel_name, area_size, unit, village, district, state, soil_type, primary_crop, is_primary)
            VALUES (@id, @user, @name, @size, @unit, @village, @district, @state, @soil, @crop, @primary)
            ON DUPLICATE KEY UPDATE parcel_name = VALUES(parcel_name), area_size = VALUES(area_size), unit = VALUES(unit), village = VALUES(village), district = VALUES(district), state = VALUES(state), soil_type = VALUES(soil_type), primary_crop = VALUES(primary_crop)",
            ("@id", p.Id), ("@user", userId), ("@name", p.ParcelName), ("@size", p.AreaSize), ("@unit", p.Unit), ("@village", p.Village ?? ""), ("@district", p.District ?? ""), ("@state", p.State ?? ""), ("@soil", p.SoilType ?? ""), ("@crop", p.PrimaryCrop ?? ""), ("@primary", p.IsPrimary));

        public async Task<List<FarmTaskItem>> GetTasksAsync(string userId)
        {
            var list = new List<FarmTaskItem>();
            using var conn = new MySqlConnection(_connectionString);
            await conn.OpenAsync();
            using var cmd = new MySqlCommand("SELECT * FROM farm_tasks WHERE user_id = @user ORDER BY is_completed, due_date", conn);
            cmd.Parameters.AddWithValue("@user", userId);
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new FarmTaskItem { Id = r.GetString("id"), ParcelId = r.GetString("parcel_id"), Title = r.GetString("title"), Subtitle = r.GetString("subtitle"), Category = r.GetString("category"), DueDate = r.GetDateTime("due_date"), IsCompleted = r.GetBoolean("is_completed"), Priority = r.GetString("priority"), Icon = r.GetString("icon") });
            return list;
        }

        public Task<bool> SaveTaskAsync(FarmTaskItem t, string userId) => RunAsync(@"INSERT INTO farm_tasks (id, parcel_id, title, subtitle, category, due_date, is_completed, priority, icon, user_id)
            VALUES (@id, @parcel, @title, @sub, @cat, @due, @done, @priority, @icon, @user)
            ON DUPLICATE KEY UPDATE title = VALUES(title), subtitle = VALUES(subtitle), category = VALUES(category), due_date = VALUES(due_date), is_completed = VALUES(is_completed), priority = VALUES(priority)",
            ("@id", t.Id), ("@parcel", t.ParcelId ?? ""), ("@title", t.Title), ("@sub", t.Subtitle ?? ""), ("@cat", t.Category ?? ""), ("@due", t.DueDate), ("@done", t.IsCompleted), ("@priority", t.Priority ?? ""), ("@icon", t.Icon ?? ""), ("@user", userId));

        public Task<bool> SaveTractorAsync(TractorItem t) => RunAsync(@"INSERT INTO tractors (id, name, brand, horse_power, drive_type, hourly_rate, daily_rate, acre_rate, location, owner_name, owner_phone, rating, total_rentals, has_driver, image_url, category, features, description, is_available)
            VALUES (@id, @name, @brand, @hp, @drive, @hour, @day, @acre, @loc, @owner, @phone, @rating, @rentals, @driver, @image, @cat, @features, @about, 1)",
            ("@id", t.Id), ("@name", t.Name), ("@brand", t.Brand ?? ""), ("@hp", t.HorsePower), ("@drive", t.DriveType ?? ""), ("@hour", t.HourlyRate), ("@day", t.DailyRate), ("@acre", t.AcreRate), ("@loc", t.Location ?? ""), ("@owner", t.OwnerName ?? ""), ("@phone", t.OwnerPhone ?? ""), ("@rating", t.Rating), ("@rentals", t.TotalRentals), ("@driver", t.HasDriver), ("@image", t.ImageUrl ?? ""), ("@cat", t.Category ?? ""), ("@features", t.Features ?? ""), ("@about", t.Description ?? ""));
    }
}
