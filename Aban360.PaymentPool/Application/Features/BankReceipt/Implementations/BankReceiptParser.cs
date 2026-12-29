using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Domain.Constansts;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;

namespace Aban360.PaymentPool.Application.Features.BankReceipt.Implementations
{
    public sealed class BankReceiptParser : IBankReceiptParser
    {
        public void Parse(BankReceiptImport import, string bankCode, string bankIdentifier)
        {
            import.Rows.Clear();
            import.Issues.Clear();
            import.Header = null;
            import.DataRowCount = 0;
            // All fields specified on pages 14-16 are ASCII numeric, even in an ANSI file.
            if (import.Content.Any(b => b is not (10 or 13) && (b < 32 || b > 126)))
            {
                import.Issues.Add(new("Encoding", "فایل باید متن ANSI با فیلدهای عددی لاتین باشد."));
                return;
            }
            string normalizedBankCode = bankCode.Trim().PadLeft(2, '0');
            // These codes were missing from the original bank seed data.
            if (string.IsNullOrWhiteSpace(bankIdentifier))
                bankIdentifier = normalizedBankCode switch { "60" => "QMB", "61" => "CTY", "66" => "DAY", _ => bankIdentifier };
            bool isMellat = normalizedBankCode == "12";
            using StringReader reader = new(Encoding.ASCII.GetString(import.Content));
            string? header = reader.ReadLine();
            bool legacy = (normalizedBankCode is "16" or "19") && header?.Length == 30;
            bool tejaratTotal = normalizedBankCode == "18" && import.FileName.StartsWith("TEJ.TOTAL.", StringComparison.OrdinalIgnoreCase);
            int dateLength = legacy ? 6 : 8;
            int amountLength = legacy || tejaratTotal ? 10 : 20;
            int countLength = legacy || tejaratTotal ? 8 : 12;
            int headerLength = 6 + dateLength + amountLength + countLength;
            int rowLength = 40 + dateLength;
            string subsidiaryPattern = isMellat ? "0?[0-9]{3}" : "[0-9]{3}";
            string suffixPattern = isMellat
                ? $@"(?:\.(?<subsidiary>{subsidiaryPattern})|(?<composite>CMP)\.[0-9]{{4}})"
                : $@"\.(?<subsidiary>{subsidiaryPattern})";
            if (normalizedBankCode == "56")
                suffixPattern = @"\.(?<subsidiary>[0-9]{3}|t037)";
            string datePattern = legacy ? (normalizedBankCode == "19" ? "[0-9]{5,6}" : "[0-9]{6}") : "[0-9]{8}";
            string copySuffix = normalizedBankCode == "14" ? "(?:_[0-9]+)?" : string.Empty;
            string embeddedSubsidiary = normalizedBankCode == "60" ? "(?<embeddedSubsidiary>[0-9]{3})?" : string.Empty;
            string namePattern = tejaratTotal
                ? @"\A(?<prefix>TEJ)\.TOTAL\.(?<date>[0-9]{8})\.txt\z"
                : $@"\A(?<prefix>[A-Z]{{3}})(?<date>{datePattern}){embeddedSubsidiary}(?<utility>[A-Z]{{2}})[0-9]{{3}}{copySuffix}{suffixPattern}\z";
            Match name = Regex.Match(import.FileName,
                namePattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!name.Success)
            {
                string message = GetFileNameError(import.FileName, bankIdentifier, normalizedBankCode, legacy, tejaratTotal);
                if (header?.Length != headerLength)
                    message += $" سربرگ (سطر ۱) نیز به‌جای {headerLength} رقم، {header?.Length ?? 0} کاراکتر دارد.";
                import.Issues.Add(new("FileName", message));
            }
            if (!Numeric(header, headerLength))
                import.Issues.Add(new("Header", $"سربرگ باید شامل {headerLength} رقم لاتین باشد؛ طول سربرگ دریافتی {header?.Length ?? 0} کاراکتر است.", 1));
            else
            {
                bool validAmount = long.TryParse(header!.AsSpan(6 + dateLength, amountLength), NumberStyles.None, CultureInfo.InvariantCulture, out long amount)
                    && amount <= long.MaxValue / 1000;
                bool validCount = int.TryParse(header.AsSpan(6 + dateLength + amountLength, countLength), NumberStyles.None, CultureInfo.InvariantCulture, out int recordCount);
                if (!validAmount)
                    import.Issues.Add(new("Total", "مبلغ کل سربرگ خارج از محدوده معتبر است.", 1));
                if (!validCount)
                    import.Issues.Add(new("Count", "تعداد سطرهای سربرگ خارج از محدوده معتبر است.", 1));

                import.Header = new()
                {
                    UtilityCode = header![..1], SubUtilityCode = header.Substring(1, 3),
                    BankCode = header.Substring(4, 2), SendDate = NormalizeDate(header.Substring(6, dateLength), legacy),
                    Amount = validAmount ? amount * 1000 : 0,
                    RecordCount = validCount ? recordCount : 0
                };
                if (!ValidDate(import.Header.SendDate))
                    import.Issues.Add(new("SendDate", "تاریخ ارسال معتبر نیست.", 1));
                if (import.Header.BankCode != normalizedBankCode)
                    import.Issues.Add(new("Bank", "کد بانک Header با بانک انتخاب‌شده مطابقت ندارد.", 1));
                if (import.Header.UtilityCode != "1")
                    import.Issues.Add(new("Utility", "فایل متعلق به آبفا نیست.", 1));
                if (name.Success)
                {
                    string prefix = name.Groups["prefix"].Value;
                    if (!prefix.Equals(bankIdentifier, StringComparison.OrdinalIgnoreCase) &&
                        !(isMellat && prefix.Equals("CMP", StringComparison.OrdinalIgnoreCase)))
                        import.Issues.Add(new("BankIdentifier", "مشخصه بانک در نام فایل با بانک انتخاب‌شده مطابقت ندارد."));
                    string fileDate = NormalizeDate(name.Groups["date"].Value.PadLeft(dateLength, '0'), legacy);
                    if (fileDate != import.Header.SendDate)
                        import.Issues.Add(new("FileSendDate", "تاریخ نام فایل با تاریخ Header مطابقت ندارد."));
                    if (!tejaratTotal && !name.Groups["utility"].Value.Equals("WA", StringComparison.OrdinalIgnoreCase))
                        import.Issues.Add(new("FileUtility", "نوع شرکت در نام فایل متعلق به آبفا نیست."));
                    bool composite = name.Groups["composite"].Success;
                    if (composite)
                    {
                        if (!prefix.Equals(bankIdentifier, StringComparison.OrdinalIgnoreCase) || import.Header.SubUtilityCode != "000")
                            import.Issues.Add(new("SubUtilityCode", $"فایل تجمیعی «{import.FileName}» باید با کد بانک «{bankIdentifier}» شروع شود و کد شرکت تابعه در سربرگ (کاراکترهای ۲ تا ۴) برابر 000 باشد؛ کد بانک در نام فایل «{prefix}» و کد شرکت تابعه در سربرگ «{import.Header.SubUtilityCode}» است.", 1));
                    }
                    else if (tejaratTotal)
                    {
                        if (import.Header.SubUtilityCode != "163")
                            import.Issues.Add(new("SubUtilityCode", $"کد شرکت تابعه در سربرگ فایل تجمیعی تجارت باید 163 باشد؛ کد دریافتی {import.Header.SubUtilityCode} است.", 1));
                    }
                    else
                    {
                        string suffix = name.Groups["subsidiary"].Value;
                        string fileSubUtilityCode = isMellat ? suffix[^3..] : suffix;
                        Group embeddedCode = name.Groups["embeddedSubsidiary"];
                        if (embeddedCode.Success && (embeddedCode.Value != fileSubUtilityCode || embeddedCode.Value != import.Header.SubUtilityCode))
                            import.Issues.Add(new("SubUtilityCode", $"کد شرکت تابعه در نام فایل «{import.FileName}» بعد از تاریخ {embeddedCode.Value}، در پسوند {fileSubUtilityCode} و در سربرگ {import.Header.SubUtilityCode} است. هر سه کد باید یکسان باشند.", 1));
                        else if (!SubsidiaryMatches(normalizedBankCode, fileSubUtilityCode, import.Header.SubUtilityCode, legacy))
                            import.Issues.Add(new("SubUtilityCode", $"کد شرکت تابعه در نام فایل «{import.FileName}» برابر {fileSubUtilityCode} است، اما در سربرگ (کاراکترهای ۲ تا ۴) برابر {import.Header.SubUtilityCode} است. لطفاً صحت کد شرکت تابعه را با بانک بررسی کنید.", 1));
                    }
                }
            }
            HashSet<string> hashes = new();
            string? line;
            int lineNumber = 1;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                import.DataRowCount++;
                if (!Numeric(line, rowLength))
                {
                    string message = $"سطر پرداخت باید شامل {rowLength} رقم لاتین باشد؛ طول سطر دریافتی {line.Length} کاراکتر است.";
                    import.Issues.Add(new("RowStructure", message, lineNumber));
                    import.Rows.Add(new BankReceiptRow
                    {
                        LineNumber = lineNumber, RawData = line,
                        Issues = new() { new("RowStructure", message, lineNumber) }
                    });
                    continue;
                }
                // Canonicalize only the legacy date; the hash matches the equivalent 48-digit row.
                string normalizedLine = legacy ? line.Insert(8, "14") : line;
                BankReceiptRow row = new()
                {
                    LineNumber = lineNumber, RawData = line, BankCode = normalizedBankCode, BranchCode = line[..6],
                    ChannelType = short.Parse(line.Substring(6, 2), CultureInfo.InvariantCulture),
                    PayDate = normalizedLine.Substring(8, 8), BillId = normalizedLine.Substring(16, 13).TrimStart('0'),
                    PaymentId = normalizedLine.Substring(29, 13).TrimStart('0'), ReferenceCode = normalizedLine.Substring(42, 6)
                };
                row.Hash = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(normalizedBankCode + ":" + normalizedLine)));
                if (!hashes.Add(row.Hash)) row.Issues.Add(new("DuplicateRow", "پرداخت در فایل تکرار شده است.", lineNumber));
                if (!ValidDate(row.PayDate)) row.Issues.Add(new("PayDate", "تاریخ پرداخت معتبر نیست.", lineNumber));
                if (!Enum.IsDefined(typeof(PaymentMethodEnum), row.ChannelType)) row.Issues.Add(new("Channel", "روش پرداخت معتبر نیست.", lineNumber));
                if (!TransactionIdGenerator.IsBillIdStructureValid(row.BillId)) row.Issues.Add(new("BillId", "ساختار شناسه قبض معتبر نیست.", lineNumber));
                if (row.BillId.Length < 2 || row.BillId[^2] != '1') row.Issues.Add(new("NotWater", "پرداخت متعلق به آبفا نیست.", lineNumber));
                if (row.PaymentId.Length < 6 || row.PaymentId[^2].ToString() != CheckDigit(row.PaymentId[..^2])
                    || row.PaymentId[^1].ToString() != CheckDigit(row.BillId + row.PaymentId[..^1]))
                    row.Issues.Add(new("PaymentId", "شناسه پرداخت معتبر نیست.", lineNumber));
                if (row.PaymentId.Length >= 6)
                    row.Amount = long.Parse(row.PaymentId[..^5], CultureInfo.InvariantCulture) * 1000;
                if (row.TransactionTypeCode is not (0 or 1)) row.Issues.Add(new("UnsupportedPaymentType", "نوع پرداخت پشتیبانی نمی‌شود.", lineNumber));
                if (row.Amount <= 0) row.Issues.Add(new("Amount", "مبلغ پرداخت باید مثبت باشد.", lineNumber));
                import.Rows.Add(row);
            }
            if (import.Header != null)
            {
                if (import.Header.RecordCount != lineNumber - 1 || import.Rows.Count != lineNumber - 1 || import.Rows.Count == 0)
                    import.Issues.Add(new("Count", "تعداد پرداخت‌های معتبر با Header مطابقت ندارد یا فایل خالی است."));
                if (import.Header.Amount != import.Rows.Sum(r => r.Amount))
                    import.Issues.Add(new("Total", "جمع مبلغ سطرها با مبلغ Header مطابقت ندارد."));
            }
        }

        // The observed short Jalali dates belong to 1400–1499; no Gregorian conversion is performed.
        private static string NormalizeDate(string value, bool legacy) => legacy ? "14" + value : value;

        private static bool SubsidiaryMatches(string bankCode, string fileCode, string headerCode, bool legacy)
        {
            // Bank-specific observed exceptions. Do not waive the subsidiary check for other codes/banks.
            if (bankCode == "56" && fileCode.Equals("t037", StringComparison.OrdinalIgnoreCase))
                return headerCode == "000";
            return fileCode == headerCode || (bankCode == "54" && fileCode == "163" && headerCode == "057")
                || (bankCode == "16" && legacy && fileCode == "090" && headerCode == "000");
        }

        private static string GetFileNameError(string fileName, string bankIdentifier, string bankCode, bool legacy, bool tejaratTotal)
        {
            bool isMellat = bankCode == "12";
            string example = $"{bankIdentifier}14050101WA001.091";
            string expected = $"الگوی مورد انتظار: {example} (کد سه‌حرفی بانک، تاریخ شمسی ۸ رقمی، WA، شماره توالی ۳ رقمی، نقطه و کد تابعه ۳ رقمی).";
            if (legacy)
                expected = $"الگوی مورد انتظار قالب قدیمی: {bankIdentifier}050101WA001.091 (تاریخ ۶ رقمی).";
            if (legacy && bankCode == "19")
                expected += " در صادرات تاریخ ۵ رقمی بدون صفر ابتدایی نیز مجاز است.";
            if (tejaratTotal)
                expected = "الگوی مورد انتظار فایل تجمیعی تجارت: TEJ.TOTAL.14050101.txt.";
            if (bankCode == "56")
                expected += " برای سامان پسوند t037 نیز مجاز است.";
            if (bankCode == "14")
                expected += " برای مسکن شماره نسخه مانند _26 قبل از نقطه نیز مجاز است.";
            if (bankCode == "60")
                expected += " برای مهر قالب QMB14050101057WA001.057 نیز مجاز است و کد تابعه بعد از تاریخ، در پسوند و سربرگ باید یکسان باشد.";
            if (isMellat)
                expected += $" برای بانک ملت پسوند ۴ رقمی با صفر اولیه و قالب تجمیعی مانند {bankIdentifier}14050101WA001CMP.1336 نیز مجاز است.";

            Match parts = Regex.Match(fileName, @"\A[A-Z]{3}(?<date>[0-9]+)[A-Z]{2}[0-9]{3}\.(?<suffix>[^.]+)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            string details = string.Empty;
            if (parts.Success)
            {
                string date = parts.Groups["date"].Value;
                string suffix = parts.Groups["suffix"].Value;
                int expectedDateLength = legacy ? 6 : 8;
                if (date.Length != expectedDateLength && !(legacy && bankCode == "19" && date.Length == 5))
                    details += $" بخش تاریخ «{date}» به‌جای {expectedDateLength} رقم، {date.Length} رقم دارد.";
                if (!Regex.IsMatch(suffix, isMellat ? @"\A0?[0-9]{3}\z" : @"\A[0-9]{3}\z") && !(bankCode == "56" && suffix.Equals("t037", StringComparison.OrdinalIgnoreCase)))
                    details += $" پسوند «{suffix}» با قالب عددی کد شرکت تابعه مطابقت ندارد.";
            }
            return $"نام فایل «{fileName}» با الگوی وصول بانکی مطابقت ندارد.{details} {expected} قالب فایل را با بانک بررسی کنید؛ صرفاً تغییر نام فایل لزوماً کافی نیست.";
        }

        private static bool Numeric(string? value, int length) => value?.Length == length && value.All(c => c >= '0' && c <= '9');
        private static bool ValidDate(string value)
        {
            try
            {
                var calendar = new PersianCalendar();
                calendar.ToDateTime(int.Parse(value[..4]), int.Parse(value.Substring(4, 2)), int.Parse(value.Substring(6, 2)), 0, 0, 0, 0);
                return true;
            }
            catch (ArgumentException) { return false; }
        }
        private static string CheckDigit(string value)
        {
            int sum = 0, weight = 2;
            for (int i = value.Length - 1; i >= 0; i--)
            {
                sum += (value[i] - '0') * weight;
                weight = weight == 7 ? 2 : weight + 1;
            }
            int remainder = sum % 11;
            return (remainder < 2 ? 0 : 11 - remainder).ToString(CultureInfo.InvariantCulture);
        }
    }
}
