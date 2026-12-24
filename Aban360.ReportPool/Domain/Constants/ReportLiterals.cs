namespace Aban360.ReportPool.Domain.Base
{
    public static class ReportLiterals
    {
        public static string WaterReceivables { get { return "گزارش مانده مطالبات آب‌بها"; } }
        public static int RayabOperator { get { return 666; } }
        public static string HandleFlat { get { return "HandleFlat"; } }
        public static string Handle { get { return "Handle"; } }
       
        public static string XApiKey => Aban360.Common.Literals.LegacyApiKey.HeaderName;
        public static string NowGenerateBillXApiKey => Aban360.Common.Literals.LegacyApiKey.Value;

        public static string RayabPersian { get { return "رایاب"; } }
        public static string Atlas { get { return "Atlas"; } }
        public static string AbAndFazelab { get { return "AbAndFazelab"; } }
        public static string Db70 { get { return "Db70"; } }
        public static string Karten75 { get { return "karten75"; } }
        public static string Kart { get { return "kart"; } }

        public static int ReaderRoleId { get { return 40; } }
        public static int AssessmentRoleId { get { return 12; } }

        public static int SaleRequestTypeId { get { return 1; } }
        public static int AfterSaleRequestTypeId { get { return 2; } }
        
        public static string RepairReturnTypeCode { get { return "5"; } }
        public static string ReturnFull { get { return "کامل"; } }
        public static string ReturnPartial { get { return "محاسبه مجدد"; } }
        public static string ReturnManual{ get { return " برگشتی دستی"; } }

        public static string Madrese { get { return "تخفیف مدارس"; } }
        public static string KomiteEmdad { get { return "کمیته امداد"; } }
        public static string Behzisti { get { return "بهزیستی"; } }
        public static string GolzarShohada { get { return "گزار شهدا"; } }
        public static string KhaneAlem { get { return "خانه عالم"; } }
        public static string Masjed { get { return "مسجد"; } }
        public static string Hoseiniye { get { return "حسینیه"; } }
        public static string DarolGhoran { get { return "دارالقران"; } }
        public static string MadaresOlomDini { get { return "مدارس علوم دینی"; } }
        public static string AmakenMazhabiVaEmamZadeh { get { return "اماکن مذهبی و امام زاده"; } }
        public static string TajmiTakhfif { get { return "تجمیع تخفیفات"; } }


        public static string Report { get { return "گزارش"; } }
        public static string RegisterDate { get { return "تاریخ ثبت"; } }
        public static string ChangeDate { get { return "تاریخ تعویض"; } }
        public static string ByZone { get { return " بر اساس ناحیه "; } }
        public static string ByRegion { get { return " بر اساس منطقه "; } }
        public static string ZoneTitle { get { return "ZoneTitle"; } }
        public static string ByDay { get { return " بر اساس روز "; } }
        public static string ByUsage { get { return " بر اساس کاربری "; } }
        public static string ByUsageGroup { get { return " بر اساس گروه کاربری "; } }
        public static string UsageTitle { get { return "UsageTitle"; } }
        public static string ByUsageAndZone { get { return " بر اساس کاربری و ناحیه "; } }
        public static string ByCustomer { get { return " بر اساس مشترک "; } }
        public static string ByBill { get { return " بر اساس قبض "; } }
        public static string ByUsageAndZoneAndDiameter { get { return " بر اساس کاربری و ناحیه و قطر انشعاب "; } }
        public static string ByChangeCause { get { return "  بر اساس علت تعویض "; } }
        public static string ByChangeDate { get { return "  تاریخ تعویض "; } }
        public static string ByRegisterDate { get { return " تاریخ ثبت "; } }
        public static string Due { get { return "جاری"; } }
        public static string Overdue { get { return "معوقه"; } }
        public static string Olgoo { get { return "الگو"; } }
        public static string CotractualCapacity { get { return "ظرفیت قراردادی"; } }

        public static string WithZone { get { return " شهری "; } }
        public static string WithVillage { get { return " روستایی "; } }

        public static string BillsHistory { get { return $"{Report} تاریخچه قبوض "; } }

        public static string EmptyUnit { get { return $"{Report} خالی از سکنه"; } }

        public static string EmptyUnitPossibility { get { return $"{Report} احتمال خالی از سکنه "; } }

        public static string EmptyUnitByBillDetail { get { return $"{Report} جزئیات خالی از سکنه - قبض"; } }
        public static string EmptyUnitByBillSummary { get { return $"{Report} خلاصه خالی از سکنه قبض"; } }


        public static string ClientValidation { get { return $"{Report} صحت سنجی اطلاعات پایه"; } }

        public static string CustomerSearch { get { return $"{Report} جستجوی مشترک"; } }

        public static string UnconfirmedSubscribers { get { return $"{Report} مشترکین ثبت قطعی نشده"; } }

        public static string UseStateReport { get { return $"وضعیت انشعاب"; } }

        public static string PrepaymentAndCalculation { get { return $"{Report} پیش پرداخت - انشعاب"; } }
        public static string ServiceLinkCalculationDetails { get { return $"{Report} ریز محاسبه - انشعاب"; } }
        public static string WaterCalculationDetails { get { return $"{Report} ریز محاسبه - آب بها"; } }

        public static string LatestWaterInvoice { get { return $"{Report} آخرین قبض"; } }
        public static string WaterInvoice { get { return $"{Report} قبض"; } }
        public static string WaterItemsInvoice { get { return $"{Report} اقلام قبض"; } }
        public static string WaterLatestList { get { return $"{Report} آخرین قبوض (پیش از 15روز اخیر)"; } }

        public static string NonPermanentBranchDetail { get { return $"{Report} جرئیات انشعاب غیر‌دائم"; } }
        public static string NonPermanentBranchSummary { get { return $"{Report} خلاصه انشعاب غیر‌دائم"; } }
        public static string Tanker { get { return $"{Report} آب تانکری"; } }

        public static string DeductionsAndDiscountsReportDetail { get { return $"{Report} جزئیات کسورات و تخفیفات"; } }
        public static string DeductionsAndDiscountsReportSummary { get { return $"{Report} خلاصه کسورات و تخفیفات"; } }

        public static string WithoutBill { get { return $"{Report} بدون صدور قبض"; } }
        public static string WithoutBillSummary { get { return $"{Report} خلاصه بدون صدور قبض"; } }

        public static string WaterIncomeAndConsumptionDetail { get { return $"{Report} جزئیات درآمد مصارف و آب‌بها"; } }
        public static string WaterIncomeAndConsumptionSummary { get { return $"{Report} خلاصه درآمد مصارف و آب‌بها"; } }

        public static string WaterReturnDetail { get { return $"{Report} جزئیات برگشتی آب‌بها"; } }
        public static string WaterReturnSummary { get { return $"{Report} خلاصه برگشتی آب‌بها"; } }

        public static string WaterIncomeDiscountDetail { get { return $"{Report} جزئیات تخفیفات آب‌بها"; } }
        public static string WaterIncomeDiscountSummary { get { return $"{Report} خلاصه تخفیفات آب‌بها"; } }


        public static string ServiceLinkDebtorCustomers { get { return $"{Report} مانده مطالبات سررسید شده"; } }
        public static string DebtorByDayDetail { get { return $"{Report} جزئیات روزنامه بدهکاران"; } }
        public static string DebtorByDaySummary { get { return $"{Report} خلاصه روزنامه بدهکاران"; } }
        public static string LinkServiceStatement { get { return $"{Report} صورت وضعیت (سامانه فروش)"; } }
        public static string PendingPaymentsDetail { get { return $"{Report} جزئیات مشترکین بدهکار"; } }
        public static string PendingPaymentsSummary { get { return $"{Report} خلاصه مشترکین بدهکار"; } }

        public static string UnspecifiedWaterPayment { get { return $"{Report} وصولی خارج سیستم _ آب بها"; } }
        public static string UnspecifiedServiceLinkPayment { get { return $"{Report} وصولی خارج سیستم - انشعاب"; } }
        public static string InvalidPayment { get { return $"{Report} وصولی نامعتبر"; } }
        public static string BankGrouped { get { return $"{Report}  وصولی به تفکیک بانک"; } }
        public static string WaterDailyBankGrouped { get { return $"{Report}  وصولی به تفکیک بانک و روز - آب بهاء"; } }
        public static string SewageDailyBankGrouped { get { return $"{Report}  وصولی به تفکیک بانک و روز - حق انشعاب"; } }
        public static string WaterPaymentDetail { get { return $"{Report} ریز وصولی ها - آب بهاء"; } }
        public static string ServiceLinkPaymentDetail { get { return $"{Report} ریز وصولی ها - حق انشعاب"; } }
        public static string WaterPaymentReceivableDetail { get { return $"{Report} جزئیات وصولی های جاری و معوقه - آب بهاء"; } }
        public static string WaterPaymentReceivableSummary { get { return $"{Report} خلاصه وصولی های جاری و معوقه - آب بهاء"; } }
        public static string ServiceLinkPaymentReceivableDetail { get { return $"{Report} جزئیات وصولی های جاری و معوقه - انشعاب"; } }
        public static string ServiceLinkPaymentReceivableSummary { get { return $"{Report} خلاصه وصولی های جاری و معوقه - انشعاب"; } }
        public static string WaterUsageGrouped { get { return $"{Report} وصولی به تفکیک کاربری - آب بهاء"; } }
        public static string WaterZoneGrouped { get { return $"{Report} وصولی به تفکیک ناحیه - آب بهاء"; } }

        public static string ServiceLinkUsageGrouped { get { return $"{Report} وصولی به تفکیک کاربری - انشعاب"; } }
        public static string ServiceLinkZoneGrouped { get { return $"{Report} وصولی به تفکیک ناحیه - انشعاب"; } }

        public static string Unpaid { get { return $"{Report} بدون وصولی"; } }
        public static string WaterModifiedBillsDetail { get { return $"{Report}  جزئیات برگشتی و اصلاحات - آب بها"; } }
        public static string WaterModifiedBillsSummary { get { return $"{Report}  خلاصه برگشتی و اصلاحات - آب بها"; } }
        public static string ServiceLinkModifiedBillsSummary { get { return $"{Report} خلاصه برگشتی و اصلاحات - انشعاب"; } }
        public static string ServiceLinkModifiedBillsDetail { get { return $"{Report} جزئیات برگشتی و اصلاحات - انشعاب"; } }

        public static string RemovedBillSummary { get { return $"{Report} خلاصه قبوض ابطال شده"; } }
        public static string RemovedBillDetail { get { return $"{Report} جزئیات قبوض ابطال شده"; } }

        public static string UnreadDetail { get { return $"{Report} جزئیات بسته و مانع طی دوره"; } }
        public static string UnreadSummary { get { return $"{Report} خلاصه بسته و مانع طی دوره"; } }


        public static string ReadingIssueDistanceBillDetail { get { return $"{Report} جزئیات فاصله قرائت تا صدور قبض "; } }
        public static string ReadingIssueDistanceBillSummary { get { return $"{Report} خلاصه فاصله قرائت تا صدور قبض"; } }



        public static string ContractualCapacity { get { return $"{Report} ظرفیت قراردادی"; } }
        public static string Usage { get { return $"{Report} باغ و اقامتگاه"; } }

        public static string HouseholdNumberDetail { get { return $"{Report} جزئیات خانوار"; } }
        public static string HouseholdNumberSummary { get { return $"{Report} خلاصه خانوار"; } }

        public static string UsageDetail { get { return $"{Report} جزئیات کاربری"; } }
        public static string UsageSummary { get { return $"{Report} خلاصه کاربری"; } }
        public static string BranchTypeChangeHistory { get { return $"{Report} تاریخچه تغیرات نوع واگذاری"; } }
        public static string UsageChangeHistory { get { return $"{Report} تاریخچه تغیرات کاربری"; } }
        public static string DeletionStateChangeHistory { get { return $"{Report} تاریخچه تغیرات وضعیت انشعاب"; } }
        public static string BasicInfoChangeHistory { get { return $"{Report} تاریخچه اطلاعات پایه"; } }
        public static string MeterChangeRandom { get { return $"{Report}تعویضی رندوم "; } }
        public static string ContractRepair { get { return $"{Report} تصحیح قرارداد"; } }
        public static string MeterChangeVerification { get { return $"{Report} صحت سنجی تعویضی"; } }


        public static string WaterMeterReplacements(string reason) => $"{Report}  کنتور های تعویضی بر اساس {reason}";
        public static string WaterMeterReplacementsSummary(string reason) => $"- {Report} خلاصه کنتور های تعویضی بر اساس {reason}";

        public static string SubscriptionEventSummary { get { return "کاردکس آب"; } }
        public static string BranchEventSummary { get { return "کاردکس انشعاب"; } }
        public static string WaterInstallationDetail { get { return "جزئیات انشعاب آب نصب شده"; } }
        public static string SewageInstallationDetail { get { return "جزئیات انشعاب فاضلاب نصب شده"; } }
        public static string WaterInstallationSummary { get { return "خلاصه انشعاب آب نصب شده"; } }
        public static string SewageInstallationSummary { get { return "خلاصه انشعاب فاضلاب نصب شده"; } }

        public static string WaterInstallationDepartmentSummary { get { return "خلاصه کارگاه نصب انشعاب آب "; } }
        public static string WaterInstallationDepartmentDetail { get { return "جزئیات کارگاه نصب انشعاب آب "; } }
        public static string SewageInstallationDepartmentSummary { get { return "خلاصه کارگاه نصب انشعاب فاضلاب "; } }
        public static string SewageInstallationDepartmentDetail { get { return "جزئیات کارگاه نصب انشعاب فاضلاب "; } }

        public static string WaterRequestDetail { get { return "جزئیات انشعاب آب واگذار شده"; } }
        public static string SewageRequestDetail { get { return "جزئیات انشعاب فاضلاب واگذار شده"; } }
        public static string WaterRequestSummary { get { return "خلاصه انشعاب آب واگذار شده "; } }
        public static string SewageRequestSummary { get { return "خلاصه انشعاب فاضلاب واگذار شده "; } }

        public static string WaterRequestNonInstalledDetail { get { return "جزئیات انشعاب آب واگذار شده و نصب نشده"; } }
        public static string SewageRequestNonInstalledDetail { get { return " جزئیات انشعاب فاضلاب واگذار شده و نصب نشده"; } }
        public static string WaterRequestNonInstalledSummary { get { return "خلاصه انشعاب آب واگذار شده و نصب نشده"; } }
        public static string SewageRequestNonInstalledSummary { get { return "خلاصه انشعاب فاضلاب واگذار شده و نصب نشده"; } }

        public static string WithoutSewageRequestSummaryByZone { get { return "خلاصه انشعاب های بدون درخواست فاضلاب بر اساس ناحیه"; } }
        public static string WithoutSewageRequestSummary { get { return "خلاصه انشعاب های بدون درخواست فاضلاب"; } }
        public static string WithoutSewageRequestDetail { get { return "جزئیات انشعاب های بدون درخواست فاضلاب"; } }

        public static string WaterDistanceRequestRegisterDetail { get { return "جزئیات فاصله واگذار تا نصب انشعاب آب"; } }
        public static string SewageDistanceRequesteRegisterDetail { get { return "جزئیات فاصله واگذار تا نصب انشعاب فاضلاب"; } }
        public static string WaterDistanceRequestRegisterSummary { get { return "خلاصه فاصله واگذار تا نصب انشعاب آب"; } }
        public static string SewageDistanceRequesteRegisterSummary { get { return "خلاصه فاصله واگذار تا نصب انشعاب فاضلاب"; } }
        public static string WaterDistanceRequestRegisterSummaryByZone { get { return "خلاصه فاصله واگذار تا نصب انشعاب آب بر اساس ناحیه"; } }
        public static string SewageDistanceRequestRegisterSummaryByZone { get { return "خلاصه فاصله واگذار تا نصب انشعاب فاضلاب بر اساس ناحیه"; } }

        public static string WaterDistanceInstallationRegisterDetail { get { return "جزئیات فاصله ثبت تا نصب انشعاب آب"; } }
        public static string SewageDistanceInstallationeRegisterDetail { get { return "جزئیات فاصله ثبت تا نصب انشعاب فاضلاب"; } }
        public static string WaterDistanceInstallationRegisterSummary { get { return "خلاصه فاصله ثبت تا نصب انشعاب آب"; } }
        public static string SewageDistanceInstallationeRegisterSummary { get { return "خلاصه فاصله ثبت تا نصب انشعاب فاضلاب"; } }

        public static string WaterDistanceDeliverToInstallDetail { get { return "جزئیات فاصله تحویل کارگزار تا نصب"; } }
        public static string WaterDistanceDeliverToInstallSummary { get { return "خلاصه فاصله تحویل کارگزار تا نصب"; } }
        public static string WaterInstallGtRequest { get { return "انشعاب آب نصب شده زودتر از واگذار"; } }


        public static string ReceivedSms { get { return $"{Report} پیامک های دریافتی"; } }
        public static string SendSmsToMobile { get { return $"{Report} پیامک ارسالی به مشترک"; } }

        public static string HandoverDetail { get { return $"{Report} جزئیات نوع واگذاری"; } }
        public static string HandoverSummary { get { return $"{Report} خلاصه نوع واگذاری"; } }


        public static string ServiceLinkRawItemsDetail { get { return $"{Report} جزئیات جمع ناخالص اقلام انشعاب"; } }//
        public static string ServiceLinkRawItemsSummary { get { return $"{Report} خلاصه جمع ناخالص اقلام انشعاب"; } }

        public static string ServiceLinkNetItemsDetail { get { return $"{Report} جزئیات جمع خالص اقلام انشعاب"; } }//
        public static string ServiceLinkNetItemsSummary { get { return $"{Report} خلاصه جمع خالص اقلام انشعاب"; } }


        public static string MalfunctionToChangeDetail { get { return $"{Report} جزئیات کنتورهای خراب تعویض شده"; } }
        public static string MalfunctionToChangeSummary { get { return $"{Report} خلاصه کنتورهای خراب تعویض` شده"; } }
        public static string MalfunctionMeterSummary { get { return $"{Report} خلاصه کنتورهای خراب"; } }
        public static string MalfunctionMeterDetail { get { return $"{Report} جزئیات کنتورهای خراب"; } }
        public static string MalfunctionMeterByDurationDetail { get { return $"{Report} جزئیات کنتورهای خراب-دوره"; } }
        public static string MalfunctionMeterByDurationSummary { get { return $"{Report} خلاصه کنتورهای خراب-دوره"; } }
        public static string MalfunctionMeterByDurationGrowthSummary { get { return $"{Report} خلاصه رشد کنتورهای خراب-دوره"; } }

        public static string WaterNetSalesDetail { get { return $"خلاصه {Report} جزئیات فروش خالص آب بها"; } }//
        public static string WaterRawSalesDetail { get { return $"خلاصه {Report} جزئیات فروش ناخالص آب بها"; } }
        public static string WaterNetSalesSummary { get { return $"خلاصه {Report} خلاصه فروش خالص آب بها"; } }
        public static string WaterRawSalesSummary { get { return $"خلاصه {Report} خلاصه فروش ناخالص آب بها"; } }

        public static string ExcessPattern { get { return $"خلاصه {Report} مازاد الگو"; } }
        public static string WaterNetIncome { get { return $"خلاصه {Report} درآمد خالص آب بها"; } }//
        public static string ReadingChecklist { get { return $" {Report} لیست قرائت و کنترل "; } }//


        public static string ReadingListDetail { get { return $"{Report} جزئیات فهرست تعداد قرائت"; } }//
        public static string ReadingListSummary { get { return $"{Report} خلاصه فهرست تعداد قرائت"; } }

        public static string ContractualAndOlgooLevel { get { return $"{Report} طبقات ظرفیت و الگو"; } }


        public static string ReadingDailyStatement { get { return $" {Report} روزنامه"; } }//

        public static string ReadingStatusStatement { get { return $" {Report} فهرست وضعیت"; } }
        public static string ReadingStatusStatementSummary { get { return $" {Report} خلاصه فهرست وضعیت"; } }

        public static string RuinedMeterIncomeDetail { get { return $" {Report} جزئیات درآمد کنتور خراب"; } }
        public static string RuinedMeterIncomeSummary { get { return $" {Report} خلاصه درآمد کنتور خراب"; } }

        public static string MeterLifeDetail { get { return $" {Report} جزئیات عمر کنتور"; } }
        public static string MeterLifeSummary { get { return $" {Report} خلاصه عمر کنتور"; } }


        public static string TagGroupSummary { get { return $" {Report} خلاصه گروه برچسب"; } }
        public static string TagGroupDetail { get { return $" {Report} جزئیات گروه برچسب"; } }

        public static string TagSummary { get { return $" {Report} خلاصه تگ"; } }
        public static string TagDetail { get { return $" {Report} جزئیات تگ"; } }

        public static string ConsumptionManagerDetail { get { return $" {Report} جزئیات مدیریت مصرف"; } }
        public static string ConsumptionManagerSummary { get { return $" {Report} خلاصه مدیریت مصرف"; } }

        public static string LowWorkingMeter { get { return $" {Report} تحلیل متوسط مصرف"; } }
        public static string CustomerInfoWithSamePhoneNumber { get { return $" {Report} شناسه قبض های یک موبایل"; } }
        public static string LatestReadingBill { get { return $" {Report} آخرین اطلاعات قرائت"; } }

        public static string ClosedSummary { get { return $" {Report} فهرست وضعیت بسته"; } }

        public static string PaymentInquiry { get { return $" {Report} استعلام پرداختی"; } }
        public static string CustomerGeneralInfo { get { return " اطلاعات پایه "; } }

        public static string MeterDuplicateChangeDetail { get { return " جزئیات تعویض تکراری "; } }
        public static string MeterDuplicateChangeSummary { get { return " خلاصه تعویض تکراری "; } }

        public static string MeterReplacementLifeDetail { get { return " جزئیات عمر کنتورهای تعویض شده "; } }
        public static string MeterReplacementLifeSummary { get { return " خلاصه عمر کنتورهای تعویض شده "; } }

        public static string WaterSaleSummary { get { return " خلاصه فروش آب‌بها "; } }
        public static string WaterSaleDetail { get { return " جزئیات فروش آب‌بها "; } }

        public static string ClientGuildSummary { get { return " خلاصه اصناف "; } }
        public static string ClientGuildDetail { get { return " جزئیات اصناف "; } }

        public static string WaterDiscountSummary { get { return " خلاصه تخفیفات آب‌بها "; } }
        public static string WaterDiscountDetail { get { return " جزئیات تخفیفات آب‌بها "; } }

        public static string UspFinancial2 { get { return "گزارش درامد2"; } }
        public static string UspPayment2 { get { return "گزارش وصولی 2"; } }

        public static string LatestCustomersInfo { get { return "آخرین اطلاعات مشترکین"; } }

        public static string InstallmentPrint { get { return "کروکی"; } }


        //Request
        public static string Tracking { get { return "درخواست ها"; } }
        public static string AssessmentDuplicate { get { return "درخواست‌های تکراری"; } }
        public static string RequestToRegister { get { return "درخواست‌های نیاز به ثبت نهایی"; } }

        public static int DisconnectId { get { return 0; } }
        public static int ConnectId { get { return 1; } }
        public static int JudicalNoticeId { get { return 2; } }
        public static string Disconnect { get { return "صدور دستور قطع"; } }
        public static string Connect { get { return "صدور دستور وصل"; } }
        public static string JudicalNotice { get { return "صدور اسناد رسمی"; } }
        public static string NoResultConnectDisconnect { get { return "دستورات قطع و وصل بدون نتیجه"; } }
        public static string ConnectDisconnectMain { get { return "خلاصه دستورات قطع/وصل/اسناد رسمی"; } }
        public static string ConnectDisconnectDetail { get { return "جزئیات دستورات قطع/وصل/اسناد رسمی"; } }
        public static string ConnectDisconnectVeryDetail { get { return "جزئیات دستورات قطع/وصل/اسناد رسمی"; } }
        public static string ConnectSetResult { get { return "انشعاب وصل گردید"; } }


        public static string UnconfirmedBillReturn { get { return "قبوض برگشتی تایید نشده."; } }
        public static string ServiceLinkPaid { get { return "وصولی حق انشعاب"; } }
        public static string ServiceLinkUnconfirmed { get { return "برگشتی تایید نشده حق انشعاب"; } }


        public static string MeterReadingNonReadCreate { get { return "قبض دسته‌ای علی‌الحساب"; } }
        public static string MeterReadingCreateFile { get { return "آپلود و محاسبه اولیه"; } }
        public static string MeterReadingExcluded { get { return "قرائت‌های خارج شده از لیست"; } }
        public static string MeterReadingUpdated { get { return "قرائت‌های ویرایش شده"; } }
        public static string MeterReadingExcelFile { get { return "قرائت"; } }
        public static string MeterReadingCompleted { get { return "تایید مبلغ شده"; } }
        public static string MeterReadingUploadedToRegistered { get { return "میانگین آپلود تا تایید مبلغ"; } }

        public static string JudicalNoticeCommand { get { return "تقاضانامه صدور اجرائیه اسناد ذمه"; } }

        public static string PriGTCurrent { get { return "در انتظار تغیرات/برگشتی"; } }
        public static string NeedEvaluate { get { return "نیاز به بررسی مجدد"; } }
        public static string Error { get { return "خطا سیستمی"; } }
        public static string DuplicateBill { get { return "قبض تکراری"; } }
        public static string Deleted_Close { get { return "حذف موقت_بسته"; } }
        public static string Deleted_Block { get { return "حذف موقت_مانع"; } }
        public static string Deleted_HasMeterNumber { get { return "حذف موقت_دارای رقم"; } }
        public static string DuplicateBill5 { get { return "قبض تکراری 5 روزه"; } }

        public static string NonRead { get { return "NonRead"; } }

        public static string CustomerLegalSummary { get { return "خلاصه مشترکین حقیقی/حقوقی"; } }
        public static string CustomerLegalDetail { get { return "جزئیات مشترکین حقیقی/حقوقی"; } }
        public static string ValidLegal { get { return "حقوقی معتبر"; } }
        public static string InValidLegal { get { return "حقوقی نامعتبر"; } }
        public static string ValidNatural { get { return "حقیقی معتبر"; } }
        public static string InValidNatural { get { return "حقیقی نامعتبر"; } }
        public static string Empty { get { return "مقدار ندارد"; } }
        public static string Invalid { get { return " اشتباه"; } }

        public static string ServiceLinkOtherExpenses { get { return "هزینه های متفرقه حق انشعاب"; } }
        public static string ReadingSequenceDetail { get { return $" {Report} توالی قرائت"; } }

        public static string FinancialStatementTotal { get { return $" {Report} صورت‌های مالی"; } }

        public static string CollectBillsReport { get { return $" {Report} تجمیع قبوض "; } }

        public static string BillReadingList { get { return $" لیست قرائت "; } }
        public static string ReadingCartable { get { return $" کارتابل قرائت"; } }
        public static string BoundCartable { get { return $" کارتابل لیست قرائت"; } }
        public static string BlockCartable { get { return $" جزئیات کارتابل لیست قرائت"; } }
        public static string ReadingTreackingFlow { get { return $" روند قرائت"; } }
        public static string ReadingDetail { get { return $" جزئیات لیست قرائت"; } }
        public static string InvalidPaymentId { get { return $" شناسه پرداخت نامعتبر "; } }
        public static string ReadingeGenerateBill{ get { return $"صدور لیست قرائت"; } }
        public static string ReadingBaseFileName { get { return "لیست قرائت {0}"; } }
        public static string ReadingBaseFilePath { get { return $"لیست قرائت"; } }
     



    }
}
