using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Application.Constant;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using DNTPersianUtils.Core;
using static Aban360.OldCalcPool.Application.Features.Processing.Helpers.TariffDateOperations;
using static Aban360.OldCalcPool.Application.Features.Processing.Helpers.TariffRuleChecker;

namespace Aban360.OldCalcPool.Application.Features.Processing.Helpers
{
    internal interface IConsumptionCalculator
    {
        ConsumptionInfo GetConsumptionInfo(MeterInfoOutputDto meterInfo, CustomerInfoOutputDto customerInfo);
        ConsumptionInfo GetConsumptionInfoWithMonthlyConsumption(MeterDateInfoWithMonthlyConsumptionOutputDto meterInfo, CustomerInfoOutputDto customerInfo);
        ConsumptionPartialInfo GetPartial(MeterInfoOutputDto meterInfo, ConsumptionInfo consumptionInfo, string nerkhDate1, string nerkhDate2, int olgooOrCapacity);
    }
    internal sealed class ConsumptionCalculator : IConsumptionCalculator
    {
        const int _monthDays = 30;
        public ConsumptionInfo GetConsumptionInfo(MeterInfoOutputDto meterInfo, CustomerInfoOutputDto customerInfo)
        {
            int consumption = 0;
            if (meterInfo.CounterStateCode.HasValue)
            {
                if (meterInfo.CounterStateCode.Value == 3)//معکوس
                {
                    consumption = GetConsumption(meterInfo.CurrentNumber, meterInfo.PreviousNumber);
                }
                else if (meterInfo.CounterStateCode.Value == 5)//دور مجدد
                {
                    consumption = GetRoundAgainConsumption(meterInfo.PreviousNumber, meterInfo.CurrentNumber);
                }
                else
                {
                    consumption = GetConsumption(meterInfo.PreviousNumber, meterInfo.CurrentNumber);
                }
            }
            else
            {
                consumption = GetConsumption(meterInfo.PreviousNumber, meterInfo.CurrentNumber);
            }
            int duration = GetDuration(meterInfo.PreviousDateJalali, meterInfo.CurrentDateJalali);
            int finalDomesticUnit = GetFinalDomesticUnit(customerInfo, meterInfo.CurrentDateJalali);
            double dailyAverage = GetDailyConsumptionAverage(consumption, duration, GetDivider(customerInfo, finalDomesticUnit));
            ConsumptionInfo consumptionInfo = new(meterInfo.PreviousDateJalali, meterInfo.CurrentDateJalali, consumption, duration, dailyAverage, finalDomesticUnit);
            return consumptionInfo;
        }
        public ConsumptionInfo GetConsumptionInfoWithMonthlyConsumption(MeterDateInfoWithMonthlyConsumptionOutputDto meterInfo, CustomerInfoOutputDto customerInfo)
        {
            int duration = GetDuration(meterInfo.PreviousDateJalali, meterInfo.CurrentDateJalali);
            int finalDomesticUnit = GetFinalDomesticUnit(customerInfo, meterInfo.CurrentDateJalali);
            double dailyAverage = meterInfo.MonthlyAverageConsumption / 30;
            double consumption = GetConsumption(dailyAverage, duration, GetDivider(customerInfo, finalDomesticUnit));
            ConsumptionInfo consumptionInfo = new(meterInfo.PreviousDateJalali, meterInfo.CurrentDateJalali, consumption, duration, dailyAverage, finalDomesticUnit);
            return consumptionInfo;
        }
        public ConsumptionPartialInfo GetPartial(MeterInfoOutputDto meterInfo, ConsumptionInfo consumptionInfo, string nerkhDate1, string nerkhDate2, int olgooOrCapacity)
        {
            DateOnly previousDate = ConvertJalaliToGregorian(meterInfo.PreviousDateJalali);
            DateOnly currentDate = ConvertJalaliToGregorian(meterInfo.CurrentDateJalali);

            DateOnly nerkhStartDate = ConvertJalaliToGregorian(nerkhDate1);
            DateOnly nerkhEndDate = ConvertJalaliToGregorian(nerkhDate2);

            DateOnly startSegment = nerkhStartDate > previousDate ? nerkhStartDate : previousDate;
            DateOnly endSegment = nerkhEndDate < currentDate ? nerkhEndDate : currentDate;

            string startSegmentJalali = startSegment.ToDateTime(TimeOnly.MinValue).ToShortPersianDateString();
            string endSegmentJalali = endSegment.ToDateTime(TimeOnly.MinValue).ToShortPersianDateString();

            int durationPartial = endSegment.DayNumber - startSegment.DayNumber;
            if (durationPartial == 0)
            {
                durationPartial = 1;
            }
            double partialConsumption = (double)consumptionInfo.Consumption / (double)consumptionInfo.Duration * durationPartial;
            double olgooOrCapacityInDuration = (double)olgooOrCapacity / (double)_monthDays * durationPartial;

            double allowedConsumption = Math.Min(olgooOrCapacityInDuration, partialConsumption);
            double disallowedConsumption = partialConsumption > allowedConsumption ? partialConsumption - allowedConsumption : 0;

            ConsumptionPartialInfo consumptionPartialInfo =
                new(partialConsumption, allowedConsumption, disallowedConsumption, durationPartial,
                startSegment, endSegment, startSegmentJalali, endSegmentJalali, olgooOrCapacityInDuration);
            return consumptionPartialInfo;
        }

        private int GetConsumption(int previousNumber, int currentNumber)
        {
            return currentNumber - previousNumber;
        }
        private int GetRoundAgainConsumption(int previousNumber, int currentNumber)
        {
            int characterCount = previousNumber.ToString().Length;
            int maximalCounter = int.Parse(new string('9', characterCount));
            int maxNumber = maximalCounter - previousNumber;

            return maxNumber + currentNumber;
        }
        private int GetDuration(string previousDate, string currentDate)
        {
            int thresholdDay = 1;
            var previousGregorian = previousDate.ToGregorianDateTime();
            var currentGregorian = currentDate.ToGregorianDateTime();
            int duration = (currentGregorian.Value - previousGregorian.Value).Days;
            if (duration < thresholdDay)
            {
                throw new InvalidBillIdException(Literals.InvalidDuration);
            }
            return duration;
        }
        private double GetDailyConsumptionAverage(int masraf, int duration, int domesticUnit)
        {
            return masraf / (double)duration / domesticUnit;
        }
        private double GetConsumption(double dailyCosumption, int duration, int domesticUnit)
        {
            double consumption = dailyCosumption * duration * domesticUnit;
            return consumption;
        }
        private int GetDivider(CustomerInfoOutputDto customerInfo, int finalDomesticUnit)
        {
            if (IsGardenAndResidence(customerInfo.UsageId))
            {
                return customerInfo.DomesticUnit + customerInfo.OtherUnit < 1 ? 1 : customerInfo.DomesticUnit + customerInfo.OtherUnit;
            }
            if (IsDomesticWithoutUnspecified(customerInfo.UsageId))
            {
                return finalDomesticUnit;
            }
            else
            {               
                return 1;
            }
        }
        private int GetFinalDomesticUnit(CustomerInfoOutputDto customerInfo, string readingDateJalali)
        {
            if(IsConstruction(customerInfo.BranchType) && IsDomesticWithoutUnspecified(customerInfo.UsageId))
            {
                return customerInfo.DomesticUnit < 1 ? 1 : customerInfo.DomesticUnit;
            }
            if (IsGardenAndResidence(customerInfo.UsageId))
            {
                //در تاریخ 11 مرداد 1405 با نظر دفتر تعرفه ها باغ و اقامتگاه بیش از یک واحد هم لحاظ میشود
                //return customerInfo.DomesticUnit < 1 ? 1 : customerInfo.DomesticUnit;//((/*customerInfo.OtherUnit + */customerInfo.DomesticUnit) == 0 ? 1 : /*customerInfo.OtherUnit + */ customerInfo.DomesticUnit);
                return customerInfo.OtherUnit + customerInfo.DomesticUnit <= 1 ? 1 : customerInfo.OtherUnit + customerInfo.DomesticUnit;
            }
            int finalHousehold = GetHouseholdUnit(customerInfo.HouseholdNumber, customerInfo.HouseholdDate, readingDateJalali);
            if (finalHousehold > 1)
            {
                return customerInfo.HouseholdNumber;//customerInfo.DomesticUnit;
            }
            return customerInfo.DomesticUnit - customerInfo.EmptyUnit < 1 ? 1 : customerInfo.DomesticUnit - customerInfo.EmptyUnit;
        }
        private int GetHouseholdUnit(int householdUnit, string? householdDate, string readingDateJalali)
        {
            if (householdUnit <= 0)
            {
                return 0;
            }
            if (string.IsNullOrWhiteSpace(householdDate))
            {
                return 0;
            }
            DateTime? expireHouseHoldGregorian = householdDate.ToGregorianDateTime();
            if (!expireHouseHoldGregorian.HasValue)
            {
                return 0;
            }
            DateTime? readingDateGregorian = readingDateJalali.ToGregorianDateTime();
            if (!readingDateGregorian.HasValue)
            {
                throw new InvalidDateException(readingDateJalali);
            }
            if (readingDateGregorian.Value < expireHouseHoldGregorian.Value)//تاریخ قرائت قبل از تاریخ ثبت خانوار
            {
                return 0;
            }
            if (expireHouseHoldGregorian.Value.AddYears(1) < readingDateGregorian.Value)// تاریخ قرائت بعد از تاریخ انقضای خانوار
            {
                return 0;
            }
            return householdUnit;
        }
    }
}
