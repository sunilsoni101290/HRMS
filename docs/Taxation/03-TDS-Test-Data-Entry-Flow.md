# TDS – Data Entry & Test Flow (PROSAEC HRMS)

Is flow se aap TDS ki logic aur calculation ko screen par entry karke verify kar sakte hain. Har step mein "Expected" diya hai; mismatch aaye to wahi step bhej dijiye.

## 0. Pehle ye ek baar karein
1. Latest code rebuild karein, API + APP restart karein, dobara login karein.
2. SQL chalayein (dry run pehle, phir `@Commit = 1`):
   - `docs\Taxation\01-TaxSlabs-Seed.sql`  (New Regime slabs: 0-4L 0%, 4-8L 5%, 8-12L 10%, 12-16L 15%, 16-20L 20%, 20-24L 25%, 24L+ 30%)
   - `docs\Taxation\02-TaxSettings.sql`  (std deduction 75,000, rebate 12L/60,000, cess 4%, surcharge tiers)
3. Financial Year **2026-2027** (Apr-2026 to Mar-2027) master mein ho aur "current" ho.
4. `dotnet test` chalayein: `IncomeTaxCalculatorTests` sab pass hone chahiye.

## 1. Unit-level check (CTC Builder, koi employee nahi chahiye)
Salary Structure Builder kholein → State: Haryana, Skill: Unskilled, PF: Ceiling, EPS member: Yes, Payroll month: **Dec 2026**, LOP 0, TDS override **0** (= auto).

| Monthly CTC | Expected Gross | Expected taxable income | Annual tax | **TDS / month** |
|---:|---:|---:|---:|---:|
| 70,000 | 64,424.04 | 6,98,090 | 0 | **0** |
| 1,50,000 | 1,41,671.74 | 16,25,060 | 1,30,012 | **10,834** |
| 2,00,000 | 1,89,951.56 | 22,04,420 | 2,61,149 | **21,762** |
| 3,00,000 | 2,86,511.19 | 33,63,130 | 6,12,497 | **51,041** |

(Ye numbers `Prosaec_Salary_Structure_2026.xlsx` ko recalculate karke nikaale gaye hain.)

Check karein:
- Right panel "Policy & calculation info" mein **TDS (Estimated from CTC)** aur workings dikhein.
- "Employee deductions" table mein **Income Tax (TDS)** line aaye; Net take-home = Gross − deductions.
- "Monthly TDS override" mein 5000 daalein → source **Manual** ho jaye aur TDS 5,000 dikhe. Wapas 0 karein → auto estimate lautna chahiye.

## 2. Payroll-level check (employee salary par TDS)
### 2.1 Test employees banayein
5 employees (ya ek hi employee ka structure badal-badal kar) – **Salary Structure** mein sirf Earning components rakhein (Basic / HRA / Special), jinka **monthly total** neeche ke "Gross" ke barabar ho. Koi existing TDS deduction line structure mein **na** rakhein.

| Case | Monthly gross | Annual tax | TDS/month (12 mahine) | TDS/month (Dec se Mar = 4 mahine) | Kya test hota hai |
|---|---:|---:|---:|---:|---|
| A | 1,00,000 | 0 | 0 | 0 | 12 lakh tak 87A rebate |
| B | 1,07,000 | 9,360 | 780 | 2,340 | 12 lakh ke thoda upar – marginal relief |
| C | 1,50,000 | 1,50,800 | 12,567 | 37,700 | normal slabs |
| D | 2,00,000 | 2,92,500 | 24,375 | 73,125 | 25% slab |
| E | 4,50,000 | 13,47,060 | 1,12,255 | 3,36,765 | 50 lakh se upar surcharge |

Taxable income (std. deduction 75,000 ke baad): A 11,25,000 · B 12,09,000 · C 17,25,000 · D 23,25,000 · E 53,25,000.

### 2.2 Tax compute karein
Taxation → **Tax Computation** → Financial Year 2026-2027 → **Compute for all employees**.
Expected: "Tax computed for N employee(s)". List mein har employee ka Regime = New, Annual Gross = gross × 12, Taxable Income, Annual Tax upar ki table jaisa.

> Mahine **aaj ki date** se March tak ginte hain. Dec 2026 mein compute karne par "Monthly TDS" = Annual tax ÷ 4 (catch-up), April mein karte to ÷ 12. Table mein dono columns isiliye diye hain.

### 2.3 Payroll generate karein (Dec 2026)
Payroll → Generate / Review → month Dec 2026 → un employees ko select karke Calculate.
Expected:
- Deductions mein **Income Tax (TDS)** line = "Monthly TDS (4 mahine)" wali value.
- TDS net se zyada kabhi nahi (warning aayegi agar cut hua).
- Component Master mein code **TDS** (Deduction) apne aap ban gaya ho.

Payroll save/process karein → **Payslip** kholein.
Expected: Deductions section mein TDS line, Total Deductions aur Net salary usse adjust. LOP/days wala section pehle jaisa.

### 2.4 Agla mahina (Jan 2027) – "till date" check
1. Case D: Dec payroll processed (TDS 73,125 kata).
2. Tax Computation → D ke saamne **Compute** dobara.
3. Expected: TDS Deducted = 73,125; Monthly TDS = (2,92,500 − 73,125) ÷ 3 = **73,125**.
4. Jan payroll calculate → TDS 73,125.

### 2.5 Salary badalne par
Case C ka structure 1,50,000 → 2,00,000 karein → **Compute** dobara → Monthly TDS badal kar naya aana chahiye. Bina Compute kiye purana TDS hi katega (jaanboojh kar – recompute manual hai).

## 3. Edge cases
| Test | Kaise | Expected |
|---|---|---|
| Structure mein pehle se TDS line | Structure mein "TDS" deduction component daalein | Payroll dobara TDS nahi katega (double deduction nahi) |
| Net se zyada TDS | Case E ka structure bahut chhote deductions + bahut bada TDS, ya gross kam karke compute purana rakhein | Warning "TDS reduced ..." aur net 0 se neeche nahi |
| Declaration (Old Regime) | Tax Declaration → Regime Old, 80C 1,50,000 → Verify → Compute | Std deduction 50,000, 80C ki chhoot, Old slabs; taxable income kam |
| Declaration Verified nahi | Draft declaration chhodein | Compute New Regime default par hi chalega |
| Slabs missing | Kisi doosre FY mein Compute | Error "No Tax Slabs are configured ..." |
| TaxSettings row nahi | `TaxSettings` mein FY ki row delete/inactive | Built-in default rules chalte hain (same numbers) |

## 4. Kuch bhi galat aaye to
Yeh bhej dijiye: employee code, month, screenshot (Tax Computation row + Payroll breakdown). Zyadatar mismatch in 3 mein se hota hai: (1) slabs/settings us FY ke liye nahi bhare, (2) Compute dobara nahi dabaya, (3) structure mein already TDS line hai.

## 5. Jaan-boojh kar alag cheezein
- CTC Builder ka TDS ek **estimate** hai (12 mahine, bonus accrual aur ₹7.5L se upar employer PF ke saath). Payslip ka TDS Taxation module ke computation se aata hai (structure ke earnings × 12, bache mahine). Dono ka rounding aur slab logic ek hi calculator se hai.
- Previous employer income/TDS, manual TDS adjustment aur payslip ka alag "Tax Summary" section abhi implement nahi hue.
