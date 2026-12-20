using System;
using System.Text;

namespace ERP.Application.Helpers
{
    public static class CurrencyTafqeetHelper
    {
        private static readonly string[] ArabicOnes =
        {
            "", "واحد", "اثنان", "ثلاثة", "أربعة", "خمسة", "ستة", "سبعة", "ثمانية", "تسعة",
            "عشرة", "أحد عشر", "اثنا عشر", "ثلاثة عشر", "أربعة عشر", "خمسة عشر", "ستة عشر",
            "سبعة عشر", "ثمانية عشر", "تسعة عشر"
        };

        private static readonly string[] ArabicTens =
        {
            "", "", "عشرون", "ثلاثون", "أربعون", "خمسون", "ستون", "سبعون", "ثمانون", "تسعون"
        };

        private static readonly string[] ArabicHundreds =
        {
            "", "مائة", "مئتان", "ثلاثمائة", "أربعمائة", "خمسمائة", "ستمائة", "سبعمائة", "ثمانمائة", "تسعمائة"
        };

        private static readonly string[] EnglishOnes =
        {
            "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine",
            "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen",
            "Seventeen", "Eighteen", "Nineteen"
        };

        private static readonly string[] EnglishTens =
        {
            "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"
        };

        public static string ConvertToWords(decimal amount, string currencyCode = "EGP", bool isArabic = true)
        {
            if (!isArabic)
            {
                return ConvertToEnglishWords(amount, currencyCode);
            }

            if (amount == 0)
                return "صفر";

            bool isNegative = amount < 0;
            decimal absAmount = Math.Abs(amount);
            long integerPart = (long)Math.Floor(absAmount);
            int decimalPart = (int)Math.Round((absAmount - integerPart) * 100m);
            if (decimalPart >= 100)
            {
                integerPart += 1;
                decimalPart -= 100;
            }

            var (mainUnitSingular, mainUnitPlural, subUnitSingular) = (currencyCode ?? "EGP").Trim().ToUpperInvariant() switch
            {
                "USD" => ("دولار أمريكي", "دولارات أمريكية", "سنت"),
                "EUR" => ("يورو", "يورو", "سنت"),
                "SAR" => ("ريال سعودي", "ريالات سعودية", "هللة"),
                "AED" => ("درهم إماراتي", "دراهم إماراتية", "فلس"),
                "KWD" => ("دينار كويتي", "دنانير كويتية", "فلس"),
                _ => ("جنيه مصري", "جنيهات مصرية", "قرش")
            };

            var sb = new StringBuilder(isNegative ? "فقط سالب " : "فقط ");
            if (integerPart > 0)
            {
                sb.Append(ConvertIntegerToArabicWords(integerPart));
                sb.Append(" ");
                sb.Append(integerPart is >= 3 and <= 10 ? mainUnitPlural : mainUnitSingular);
            }

            if (decimalPart > 0)
            {
                if (integerPart > 0) sb.Append(" و ");
                sb.Append(ConvertIntegerToArabicWords(decimalPart));
                sb.Append(" ");
                sb.Append(subUnitSingular);
            }

            sb.Append(" لا غير");
            return sb.ToString();
        }

        /// <summary>
        /// Converts a numeric monetary amount to proper English words with main and sub currency units.
        /// </summary>
        public static string ConvertToEnglishWords(decimal amount, string currencyCode = "EGP")
        {
            if (amount == 0)
                return "Zero";

            bool isNegative = amount < 0;
            decimal absAmount = Math.Abs(amount);
            long integerPart = (long)Math.Floor(absAmount);
            int decimalPart = (int)Math.Round((absAmount - integerPart) * 100m);
            if (decimalPart >= 100)
            {
                integerPart += 1;
                decimalPart -= 100;
            }

            var normalizedCode = string.IsNullOrWhiteSpace(currencyCode) ? "EGP" : currencyCode.Trim().ToUpperInvariant();
            var (mainSingular, mainPlural, subSingular, subPlural) = normalizedCode switch
            {
                "EGP" => ("Egyptian Pound", "Egyptian Pounds", "Piaster", "Piasters"),
                "USD" => ("US Dollar", "US Dollars", "Cent", "Cents"),
                "EUR" => ("Euro", "Euros", "Cent", "Cents"),
                "SAR" => ("Saudi Riyal", "Saudi Riyals", "Halala", "Halalas"),
                "AED" => ("UAE Dirham", "UAE Dirhams", "Fils", "Fils"),
                "KWD" => ("Kuwaiti Dinar", "Kuwaiti Dinars", "Fils", "Fils"),
                "GBP" => ("British Pound", "British Pounds", "Penny", "Pence"),
                _ => (normalizedCode, normalizedCode, "Cent", "Cents")
            };

            var sb = new StringBuilder(isNegative ? "Minus " : "Only ");
            if (integerPart > 0)
            {
                sb.Append(ConvertIntegerToEnglishWords(integerPart));
                sb.Append(' ');
                sb.Append(integerPart == 1 ? mainSingular : mainPlural);
            }

            if (decimalPart > 0)
            {
                if (integerPart > 0) sb.Append(" and ");
                sb.Append(ConvertIntegerToEnglishWords(decimalPart));
                sb.Append(' ');
                sb.Append(decimalPart == 1 ? subSingular : subPlural);
            }

            return sb.ToString();
        }

        private static string ConvertIntegerToEnglishWords(long number)
        {
            if (number == 0) return "Zero";
            if (number < 0) return "Minus " + ConvertIntegerToEnglishWords(-number);

            var parts = new System.Collections.Generic.List<string>();

            if (number >= 1_000_000_000)
            {
                parts.Add($"{ConvertEnglishHundreds(number / 1_000_000_000)} Billion");
                number %= 1_000_000_000;
            }
            if (number >= 1_000_000)
            {
                parts.Add($"{ConvertEnglishHundreds(number / 1_000_000)} Million");
                number %= 1_000_000;
            }
            if (number >= 1_000)
            {
                parts.Add($"{ConvertEnglishHundreds(number / 1_000)} Thousand");
                number %= 1_000;
            }
            if (number > 0)
            {
                parts.Add(ConvertEnglishHundreds(number));
            }

            return string.Join(" ", parts);
        }

        private static string ConvertEnglishHundreds(long number)
        {
            var sb = new StringBuilder();
            long hundreds = number / 100;
            long remainder = number % 100;

            if (hundreds > 0)
            {
                sb.Append(EnglishOnes[hundreds]);
                sb.Append(" Hundred");
                if (remainder > 0) sb.Append(' ');
            }

            if (remainder > 0)
            {
                if (remainder < 20)
                {
                    sb.Append(EnglishOnes[remainder]);
                }
                else
                {
                    long tens = remainder / 10;
                    long ones = remainder % 10;
                    sb.Append(EnglishTens[tens]);
                    if (ones > 0)
                    {
                        sb.Append('-');
                        sb.Append(EnglishOnes[ones]);
                    }
                }
            }

            return sb.ToString();
        }

        private static string ConvertIntegerToArabicWords(long number)
        {
            if (number == 0) return "";
            if (number < 0) return "سالب " + ConvertIntegerToArabicWords(-number);

            var sb = new StringBuilder();

            if (number >= 1_000_000_000)
            {
                long billions = number / 1_000_000_000;
                sb.Append(ConvertGroup(billions, "مليار", "ملياران", "مليارات"));
                number %= 1_000_000_000;
                if (number > 0) sb.Append(" و ");
            }

            if (number >= 1_000_000)
            {
                long millions = number / 1_000_000;
                sb.Append(ConvertGroup(millions, "مليون", "مليونان", "ملايين"));
                number %= 1_000_000;
                if (number > 0) sb.Append(" و ");
            }

            if (number >= 1_000)
            {
                long thousands = number / 1_000;
                sb.Append(ConvertGroup(thousands, "ألف", "ألفان", "آلاف"));
                number %= 1_000;
                if (number > 0) sb.Append(" و ");
            }

            if (number > 0)
            {
                sb.Append(ConvertHundreds(number));
            }

            return sb.ToString();
        }

        private static string ConvertGroup(long val, string singular, string dual, string plural)
        {
            if (val == 1) return singular;
            if (val == 2) return dual;
            if (val is >= 3 and <= 10) return ConvertHundreds(val) + " " + plural;
            return ConvertHundreds(val) + " " + singular;
        }

        private static string ConvertHundreds(long val)
        {
            var sb = new StringBuilder();
            long hundreds = val / 100;
            long remainder = val % 100;

            if (hundreds > 0)
            {
                sb.Append(ArabicHundreds[hundreds]);
                if (remainder > 0) sb.Append(" و ");
            }

            if (remainder > 0)
            {
                if (remainder < 20)
                {
                    sb.Append(ArabicOnes[remainder]);
                }
                else
                {
                    long ones = remainder % 10;
                    long tens = remainder / 10;

                    if (ones > 0)
                    {
                        sb.Append(ArabicOnes[ones]);
                        sb.Append(" و ");
                    }
                    sb.Append(ArabicTens[tens]);
                }
            }

            return sb.ToString();
        }
    }
}
