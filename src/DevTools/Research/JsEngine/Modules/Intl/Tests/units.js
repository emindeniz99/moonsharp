// Every unit and every currency in use, in the plural forms of each language.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "pt-PT", "es-MX", "fr-CA", "zh-TW", "en-AU"], numbers = [0, 1, 2, 3, 7, 11, 1.5, 100, 1000000];
	const units = "acre bit byte celsius centimeter day degree fahrenheit fluid-ounce foot gallon gigabit gigabyte gram hectare hour inch kilobit kilobyte kilogram kilometer liter megabit megabyte meter microsecond mile mile-scandinavian milliliter millimeter millisecond minute month nanosecond ounce percent petabyte pound second stone terabit terabyte week yard year mile-per-hour mile-per-gallon meter-per-second liter-per-kilometer gram-per-liter byte-per-day".split(" ");
	const currencies = "AED AFN ALL AMD ANG AOA ARS AUD AWG AZN BAM BBD BDT BHD BIF BMD BND BOB BRL BSD BTN BWP BYN BZD CAD CDF CHF CLP CNY COP CRC CUP CVE CZK DJF DKK DOP DZD EGP ERN ETB EUR FJD FKP GBP GEL GHS GIP GMD GNF GTQ GYD HKD HNL HTG HUF IDR ILS INR IQD IRR ISK JMD JOD JPY KES KGS KHR KMF KPW KRW KWD KYD KZT LAK LBP LKR LRD LSL LYD MAD MDL MGA MKD MMK MNT MOP MRU MUR MVR MWK MXN MYR MZN NAD NGN NIO NOK NPR NZD OMR PAB PEN PGK PHP PKR PLN PYG QAR RON RSD RUB RWF SAR SBD SCR SDG SEK SGD SHP SLE SOS SRD SSP STN SYP SZL THB TJS TMT TND TOP TRY TTD TWD TZS UAH UGX USD UYU UZS VES VND VUV WST XAF XCD XOF XPF YER ZAR ZMW DEM FRF ITL".split(" ");
	const out = [];

	for (const l of languages) {
		for (const unit of units)
			for (const unitDisplay of ["long", "short", "narrow"]) {
				const f = new Intl.NumberFormat(l, { style: "unit", unit, unitDisplay });
				out.push(l + " " + unit + " " + unitDisplay + ": " + numbers.map(n => f.format(n)).join("; "));
			}

		// Those with a name of their own, and those that are put together.
		for (const unit of ["kilometer-per-hour", "mile-per-gallon", "liter-per-kilometer", "byte-per-day", "gram-per-liter", "meter-per-minute", "day-per-week", "percent-per-year", "foot-per-inch", "liter-per-acre", "meter-per-degree", "byte-per-bit", "kilogram-per-hectare", "second-per-mile-scandinavian"])
			for (const unitDisplay of ["long", "short", "narrow"]) {
				if (unit === "percent-per-year" && unitDisplay !== "long")
					continue; // ICU forgets the year

				const f = new Intl.NumberFormat(l, { style: "unit", unit, unitDisplay });
				out.push(l + " " + unit + " " + unitDisplay + ": " + numbers.map(n => f.format(n)).join("; "));
			}

		for (const currency of currencies)
			for (const currencyDisplay of ["symbol", "narrowSymbol", "code", "name"]) {
				if (l === "tr" && currency === "TRY" && currencyDisplay === "name")
					continue; // ICU writes "₺5,00 Türk lirası", the sign and the name

				const f = new Intl.NumberFormat(l, { style: "currency", currency, currencyDisplay });
				out.push(l + " " + currency + " " + currencyDisplay + ": " + (currencyDisplay === "name" ? numbers : [-1234.5]).map(n => f.format(n)).join("; "));
			}
	}

	return out.join("\n");
})()
