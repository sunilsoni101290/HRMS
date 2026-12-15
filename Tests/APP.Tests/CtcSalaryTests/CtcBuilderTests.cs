using Application.DTOs.Payroll;
using Application.Services.PayrollService;
using Xunit;

namespace APP.Tests.CtcSalaryTests
{
    public class CtcBuilderTests
    {
        private static CtcStatutoryResult Sample()
        {
            var r = new CtcStatutoryResult();
            r.Lines.Add(new CtcStatLine { Code = "BASIC", Name = "Basic", Group = "Earning", Monthly = 15220.71m });
            r.Lines.Add(new CtcStatLine { Code = "CONV", Name = "Conveyance", Group = "Earning", Monthly = 0m });
            r.Lines.Add(new CtcStatLine { Code = "EPF_EE", Name = "Employee PF", Group = "EmployeeDeduction", Monthly = 1826m });
            r.Lines.Add(new CtcStatLine { Code = "EPF_ER", Name = "Employer EPF", Group = "EmployerContribution", Monthly = 558m });
            r.Lines.Add(new CtcStatLine { Code = "GRATUITY", Name = "Gratuity", Group = "EmployerContribution", Monthly = 731.76m });
            return r;
        }

        [Fact]
        public void PayrollLines_Contain_Only_Earnings_And_Employee_Deductions()
        {
            var codes = CtcBuilderService.PayrollLines(Sample()).Select(l => l.Code).ToList();
            Assert.Contains("BASIC", codes);
            Assert.Contains("EPF_EE", codes);
            Assert.DoesNotContain("EPF_ER", codes);
            Assert.DoesNotContain("GRATUITY", codes);
        }

        [Fact]
        public void PayrollLines_Skip_Zero_Amounts()
            => Assert.DoesNotContain(CtcBuilderService.PayrollLines(Sample()), l => l.Code == "CONV");

        [Fact]
        public void PayrollLines_Type_Earning_1_Deduction_2()
        {
            var l = CtcBuilderService.PayrollLines(Sample());
            Assert.Equal(1, l.First(x => x.Code == "BASIC").Type);
            Assert.Equal(2, l.First(x => x.Code == "EPF_EE").Type);
        }
    }
}
