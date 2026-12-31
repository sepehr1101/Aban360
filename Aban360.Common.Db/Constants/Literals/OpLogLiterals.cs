namespace Aban360.Common.Db.Constants.Literals
{
    public static class OpLogLiterals
    {
        public static string AdvancePaymentRequestOpLog => "درخواست قبض پیش دریافت بابت شناسه قبض: {0} به مبلغ: {1} ریال، شناسه پرداخت تولید شده: {2}";
        public static string MeterReadingFileInportOpLog => @"فایل قرائت آپلود شد.شناسه فایل:{0}  نام فایل:{1}  تعداد سطر{2}";
        public static string MeterReadingFileConsumptionCheckOpLog => @"فایل قرائت، تایید مصرف شد.شناسه فایل:{0}  نام فایل:{1}  ";
        public static string GenerateBillIssueRemianedOpLog => @"قبض تسویه صادر شد. شناسه قبض:{0}  شناسه پرداخت:{1}  مبلغ:{2}";
        public static string GenerateBatchBillOpLog => @"قبض دسته‌ای صادر شد. ناحیه:{0}  تعداد قبض:{1}";
        public static string GenerateBillOpLog => @"قبض صادر شد. شناسه قبض:{0}  شناسه پرداخت:{1}  مبلغ:{2}";
        public static string GenerateFreeBillOpLog => @"قبض با رقم قبلیصادر شد. شناسه قبض:{0}  شناسه پرداخت:{1}  مبلغ:{2}";
        public static string NowGenerateBillRequestOpLog => @" - درخواست صدور قبض (از طریق سایر درگاه‌ها) ثبت شد. شناسه قبض:{0}  رقم کنتور:{1} شماره تلفن همراه {2}";
        public static string NowGenerateBillRequestSuccessedOpLog => @" -  صدور قبض (از طریق سایر درگاه‌ها) با موفقیت انجام شد. شناسه قبض:{0}  رقم کنتور:{1} شماره تلفن همراه {2}";
        public static string NowGenerateBillRequestFailedOpLog => @" -  صدور قبض (از طریق سایر درگاه‌ها) با خطا روبرو شد. شناسه قبض:{0}  رقم کنتور:{1} شماره تلفن همراه {2}";
        public static string NowGenerateBillOpLog => @"سامانه تلفنی";
        public static string RemoveBillOpLog => @"قبض ابطال شد.  شناسه جدول:{0}  شناسه قبض:{1}.";
        public static string BillInstallmentOpLog => @"اقساط قبض انجام شد. شناسه قبض:{0}  مبلغ کل:{1}  تعداد اقساط:{2}  پیش پرداخت:{3}  درصد پیش پرداخت:{4}";
        public static string BillInstallmentUpdateOpLog => @"ویرایش قسط آب‌بها انجام شد. شناسه قبض:{0} شناسه قسط:{1} مبلغ قبلی:{2}  مبلغ فعلی:{3}  مهلت قبلی:{4}  مهلت فعلی:{5}";
        public static string BillInstallmentRemoveOpLog => @"قسط آب‌بها حذف شد. شناسه قبض:{0} شناسه قسط:{1}";
        public static string BillInstallmentManualOpLog => @"اقساط قبض انجام شد. شناسه قبض:{0}  مبلغ کل:{1}  تعداد اقساط:{2}  پیش پرداخت:{3}";
        public static string BillReturnOpLog => @"درخواست قبض برگشتی {0} انجام شد. شناسه قبض:{1}  تعداد قبض:{2}  از تاریخ:{3} تا تاریخ:{4}  مبلغ برگشتی:{5}  کد تایید:{6}";
        public static string BillReturnConfirmedOpLog => @"تایید نهایی قبض برگشتی انجام شد. شناسه قبض:{0}  تعداد قبض:{1}  از تاریخ:{2} تا تاریخ:{3}  مبلغ برگشتی:{4}  کد تایید:{5}";
        public static string BillReturnDeletedOpLog => @"قبض برگشتی تایید نشده، حذف شد. شناسه قبض:{0}  از تاریخ:{1}   تا تاریخ:{2}   کد تایید:{3}";
        public static string BillReturnedDeletedOpLog => @"قبض برگشتی تایید شده، حذف شد.شناسه قبض:{0} شناسه جدول برگشتی:{1}  شناسه جدید: {2}";
        //public static string BillReturnedManualInsertOpLog => @"قبض برگشتی دستی صادر شد.شناسه قبض:{0}  تعداد قبض:{1}  از تاریخ:{2} تا تاریخ:{3}  مبلغ:{4}  کد تایید:{5}";
        public static string BillReturnedManualInsertOpLog => @"درخواست قبض برگشتی دستی صادر شد.شناسه قبض:{0}  تعداد قبض:{1}  از تاریخ:{2} تا تاریخ:{3}  مبلغ:{4}  کد تایید:{5}";
        public static string TankerInsertOpLog => @"قبض فروش به تانکر صادر شد.توسط:{0} تاریخ:{1} کد ناحیه:{2} شناسه قبض:{3} ردیف:{4} مبلغ:{5}";
        public static string TankerDeleteOpLog => @"قبض فروش به تانکر حذف شد.توسط:{0} تاریخ:{1} کد ناحیه:{2} شناسه قبض:{3} ردیف:{4} مبلغ:{5}";
        public static string RequestOfferingInsertOpLog => @"آیتم {0} برای شماره درخواست{1} ایجاد شد. مبلغ{2}  نوع آیتم {3}";
        public static string ServiceLinkReturnOpLog => @"برگشتی حق انشعاب انجام شد. شناسه قبض{0}  مبلغ{1}";
        public static string ServiceLinkOtherExpensesOpLog => @"هزینه متفرقه حق انشعاب ذخیره شد. شناسه قبض{0}  مبلغ{1}  با احتساب مالیات:{2}";
        public static string ServiceLinkReturnDisconnectOpLog => @"برگشتی حق انشعاب-برچیدن انشعاب انجام شد. شناسه قبض{0}  مبلغ{1}";
        public static string ServiceLinkRegisterManualOpLog => @"وصولی دستی حق انشعاب انجام شد. شناسه قبض:{0}  مبلغ:{1}";
        public static string ServiceLinkDeleteManualOpLog => @"حذف وصولی دستی حق انشعاب انجام شد. شناسه قبض:{0}  مبلغ:{1}";
        public static string ServiceLinkReturnRemoved => @"قبض برگشتی حق انشعاب حذف شد. شناسه قبض:{0}  تاریخ:{1}  مبلغ:{2}  نوع قبض:{3}  نوع درخواست:{4}";
        public static string ServiceLinkReturnConfirmedOpLog => @"برگشتی دسته‌ای حق انشعاب انجام شد. شناسه قبض:{0}  تعداد برگشتی:{1}";

        public static string ServiceLinkConnectInsertOpLog => @"صدور دستور وصل انجام شد. شناسه قبض:{0}";
        public static string ServiceLinkConnectByOfferingInsertOpLog => @"صدور دستور وصل انجام شد. شناسه قبض:{0} مبلغ:{1} با احتساب مالیات:{2}";
        public static string ServiceLinkDisconnectInsertOpLog => @"صدور دستور قطع انجام شد. شناسه قبض:{0}  علت:{1}";
        public static string ServiceLinkConnectSetResultOpLog => @"ثبت نتیجه وصل انجام شد. شناسه قبض:{0}";
        public static string ServiceLinkDisconnectSetResultOpLog => @"ثبت نتیجه قطع انجام شد. شناسه قبض:{0}  نتیجه:{1}";
        public static string ServiceLinkConnectRemoveOpLog => @"دستور وصل حذف شد. شناسه قبض:{0}  شناسه جدول:{1}";
        public static string ServiceLinkDisconnectRemoveOpLog => @"دستور قطع حذف شد. شناسه قبض:{0}  شناسه جدول:{1}";
        public static string ConCompanyInsertOpLog => @"پیمانکار قطع/وصل ایجاد شد. نام شرکت:{0}  نام نماینده:{1}";
        public static string ConCompanyUpdateOpLog => @"پیمانکار قطع/وصل ویرایش شد. نام شرکت:{0}  نام نماینده:{1}";
        public static string ConCompanyRemoveOpLog => @"پیمانکار قطع/وصل حذف شد. نام شرکت:{0}  نام نماینده:{1}";
        public static string ConCompanyPersonnelInsertOpLog => @"مامور وصول پیمانکار قطع/وصل ایجاد شد. نام مامور:{0}  کدملی:{1}";
        public static string ConCompanyPersonnelUpdateOpLog => @"مامور وصول پیمانکار قطع/وصل ویرایش شد. نام مامور:{0}  کدملی:{1}";
        public static string ConCompanyPersonnelRemoveOpLog => @"مامور وصول پیمانکار قطع/وصل حذف شد. نام مامور:{0}  کدملی:{1}";
        public static string JudicalNoticeCommandInsertOpLog => @"دستور اسناد رسمی ایجاد شد. شناسه قبض:{0}  مبلغ بدهی:{1}  نام شرکت:{2}  نام نماینده:{3}";
        public static string JudicalNoticeSetResultOpLog => @"نتیجه اسناد رسمی ثبت شد. شناسه قبض:{0}  نتیجه:{1}  کد پیگیری قوه قضاییه:{2}";

        public static string UserCreate => @"کاربر ایجاد شد. نام کامل:{0}  نام کاربری:{1}  تلفن همراه:{2}";
        public static string UserUpdate => @"کاربر ویرایش شد. شناسه کاربر:{0}  نام کامل :از {1} به {2}  نام کاربری:از {3} به {4}  تلفن همراه:از {5} به {6}";
        public static string UserDelete => @"کاربر حذف شد. شناسه کاربر:{0}";

        public static string MeterFlowRemoveOpLog => @"فایل قرائت حذف شد. نام قبلی فایل:{0}  نام فعلی فایل:{1} ناحیه:{2}";
        public static string ChangeDateBatchOpLog => @"تاریخ قرائت‌های فایل ویرایش شد.شناسه فایل:{0}  از اشتراک:{1}  تا اشتراک:{2}  تعدا قرائت:{3}  ویرایش به تاریخ:{4}";

        public static string AbonmanInsertOpLog => @"فرمول آبونمان ایجاد شد.کاربری:{0}  فرمول:{1}  از تاریخ:{2}  تا تاریخ:{3}";
        public static string AbonmanUpdateOpLog => @"فرمول آبونمان ویرایش شد.کاربری از {0} به {1} / فرمول از {2} به {3}  /  از تاریخ {4} به {5}  / تا تاریخ {6} به {7}";
        public static string NerkhInsertOpLog => @"نرخ کاربری ایجاد شد.کاربری:{0}  فرمول:{1}  از تاریخ:{2}  تا تاریخ:{3}";
        public static string NerkhUpdateOpLog => @"نرخ کاربری ویرایش شد.کاربری از {0} به {1} / فرمول از {2} به {3}  /  از تاریخ {4} به {5}  / تا تاریخ {6} به {7}";
        public static string SInsertOpLog => @"الگو(S) ایجاد شد. الگو:{0}  ناحیه:{1}   از تاریخ:{2}   تا تاریخ:{3}";
        public static string SUpdateOpLog => @"الگو(S) ویرایش شد. الگو: از {0} به {1}  /  ناحیه: از {2} به {3}  /  از تاریخ: از {4} به {5}  /  تا تاریخ: از {6} به {7}";
        public static string SDeleteOpLog => @"الگو(S) حذف شد. شناسه:{0}  الگو:{1}  ناحیه:{2}   از تاریخ:{3}   تا تاریخ:{4}";
        public static string ZaribCInsertOpLog => @"ظریبC ایجاد شد. C:{0}  از تاریخ:{1}   تا تاریخ:{2}";
        public static string ZaribCUpdateOpLog => @"ظریبC ویرایش شد. C: از {0} به {1}  /  از تاریخ: {2} به {3}  /  تا تاریخ: {4} به {5}";
        public static string ZaribCDeleteOpLog => @"ظریبC حذف شد. شناسه:{0}";
        public static string ZaribInsertOpLog => @"ظریب ایجاد شد. ناحیه:{0}  ظریب بها:{1} ";
        public static string ZaribUpdateOpLog => @"ظریب ویرایش شد. ناحیه: از {0} به {1}  /  ظریب بها: از {2} به {3} ";

        public static string UsageGroup1InsertOpLog => @"گروه کاربری1 ایجاد شد. نام گروه:{0}";
        public static string UsageGroup1UpdateOpLog => @"گروه کاربری1 ویرایش شد. نام گروه: از {0} به {1}";
        public static string UsageGroup1DeleteOpLog => @"گروه کاربری1 حذف شد. نام گروه:{0}";
        public static string UsageGroup2InsertOpLog => @"گروه کاربری2 ایجاد شد. نام گروه:{0}";
        public static string UsageGroup2UpdateOpLog => @"گروه کاربری2 ویرایش شد. نام گروه: از {0} به {1}  /  شناسه گروه1: از {2} به {3}";
        public static string UsageGroup2DeleteOpLog => @"گروه کاربری2 حذف شد. نام گروه:{0}";
        public static string UsageGroup3InsertOpLog => @"گروه کاربری3 ایجاد شد.شناسه گروه کاربری 2:{0} تعداد:{1}";
        public static string UsageGroup3UpdateOpLog => @"گروه کاربری3 ویرایش شد. کاربری: از {0} به {1}  /  شناسه گروه2: از {2} به {3}";
        public static string UsageGroup3DeleteOpLog => @"گروه کاربری3 حذف شد. شناسه جدول:{0}";
        public static string UsageGroup3DeleteListOpLog => @"گروه کاربری3 حذف شد. شناسه گروه کاربری 2:{0}  تعداد :{1}";

        public static string RequestReAssessmentSetTimeOpLog => @"درخواست ارزیابی مجددانجام شد. شماره پیگیری:{0}  شناسه یکتا جدول  ارزیابی:{1}";
        public static string RequestAssessmentSetTimeOpLog => @"";
        public static string RequestAssessmentCompletionOpLog => @"درخواست تکمیل ارزیابی انجام شد. شماره پیگیری:{0}  شناسه یکتا جدول ارزیابی:{1}";
        public static string RequestConfirmTracking => @"ثبت قطعی درخواست انجام شد. شماره پیگیری:{0} ناحیه:{1}  شناسه جدول لاگ اطلاعات کاربر:{2}";
        public static string RequestBrokerResendSms => "ارسال مجدد پیامک ارجاع به کارگزار بابت شماره پیگیری {0} و شناسه قبض {1} به شماره همراه {2} انجام شد.";
        public static string RequestBrokerKitUpdate => "کیت کارگزار برای شماره پیگیری {0} در ناحیه {1} به کد {2} تغییر کرد.";
        public static string SetBillIdAssignment => "اختصاص ردیف و شناسه قبض. شماره پیگیری:{0} ناحیه:{1} ردیف:{2} شناسه قبض:{3}";
        public static string SubscriptionAssignmentByTrackNumberUpdateOpLog => @"انتساب اشتراک با شماره پیگیری انجام شد. شماره پیگیری:{0}";

        public static string MeterApkFileInsertOpLog => @"فایل برنامه قرائت ذخیره شد. نام:{0}  ورژن:{1}";
        public static string MeterApkFileUdpateIsActiveOpLog => @"اعتبار فایل برنامه قرائت ویرایش شد. شناسه فابل معتبر:{0}";
        public static string MeterApkFileRemoveOpLog => @"فایل برنامه قرائت حذف شد. شناسه فایل:{0}";

        public static string BillIdTagListInsert => @"فایل اکسل برچسب آپلود شد. نام فایل:{0}  تعداد مشترک:{1}";
        public static string BillIdTagListDelete => @"لیست مشترکین دارای تگ حذف شد. تعداد شناسه تگ وارد شده:{0}  تعداد انتساب‌های حذف شده:{1}";

        public static string SubscriptionAssignmentUpdate => @"انتساب اشتراک ویرایش شد. شناسه قبض:{0}";
        public static string CustomerHouseholdUpdateOpLog => @"خانواری ویرایش شد. شناسه قبض:{0} ";
        public static string MeterInstallationUpdateOpLog => @"تاریخ نصب ویرایش شد. شناسه قبض:{0} ";
        public static string CustomerEmptyUnitUpdateOpLog => @"تعداد خالی از سکنه ویرایش شد. شناسه قبض:{0} ";
        public static string CustomerBranchTypeUpdateOpLog => @"نوع واگذاری ویرایش شد. شناسه قبض:{0} ";
        public static string CustomerDeletionStateUpdateOpLog => @"وضعیت انشعاب ویرایش شد. شناسه قبض:{0}  ردیف:{1}  ناحیه:{2}  وضعیت قبلی:{3}  وضعیت فعلی:{4}";
        public static string CustomerEstateUpdateOpLog => @"اطلاعات واحد و ملک ویرایش شد. شناسه قبض:{0}";
        public static string CustomerTechnicalUpdateOpLog => @"مشخصات فنی ویرایش شد. شناسه قبض:{0}";
        public static string CustomerMobileNumberUpdateOpLog => @"تلفن همراه مشترک ویرایش شد. شناسه قبض:{0}";
        public static string CustomerFullUpdateOpLog => @"ویرایش کامل اطلاعات مشترک انجام شد. شناسه قبض:{0}";

        public static string CollectBillsDetailInsertOpLog => @"اطلاعات فایل قبوض تجمیعی ذخیره شد.شناسه گروه:{0}   مرحله:{1} ";
        public static string CollectBillsDetailUpdateOpLog => @"اطلاعات فایل قبوض تجمیعی ویرایش شد.شناسه گروه:{0}   مرحله:{1} ";
      
        public static string BillReturnCauseInsertOpLog => @"علت برگشتی آب‌بها ایجاد شد. کد:{0}  عنوان:{1}  نمایش در لیست:{2}  اعتبار رقم قبلی:{3}  برگشتی محاسبه مجدد:{4}";
        public static string BillReturnCauseUpdateOpLog => @"علت برگشتی آب‌بها ویرایش شد.شناسه:{0}  کد:از{1}به{2}  عنوان:از-{3}-به-{4}-  نمایش در لیست:از{5}به{6}  اعتبار رقم قبلی:از{7}به{8}  برگشتی محاسبه مجدد:از{9}به{10}";
        public static string BillReturnCauseDeleteOpLog => @"علت برگشتی آب‌بها حذف شد. شناسه:{0}";
        
        public static string OpenKmRemoveFileOpLog => @"فایل بایگانی الکترونیک حذف شد. شناسه فایل:{0}  دایرکتوری:{1}";
        public static string OpenKmAddFileOpLog => @"فایل بایگانی الکترونیک ایجاد شد. شناسه فایل:{0}  عنوان:{1}";

        public static string MeterReadingInsertOpLog => @"صدور لیست دسته ای انجام شد. شناسه دسته:{0}";

        public static string Article11InsertOpLog => @"ماده11 انشعاب ایجاد شد. ناحیه:{0}  از تاریخ:{1}  تا تاریخ:{2}";
        public static string Article11DeleteOpLog => @"ماده11 انشعاب ایجاد شد.";


    }
}
