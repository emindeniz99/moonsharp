namespace JsEngine
{
	// What belongs to no language: regions, currencies and digits. Written by Data/make.mjs from CLDR 48.2.0: change nothing here.
	// Copyright © 2004-2025 Unicode, Inc. Unicode License v3, https://www.unicode.org/license.txt
	static class SharedData
	{
		internal const string Text = @"days.1=001 GU UM US VI
days.4=AD AN AT AX BE BG CH CZ DE DK EE ES FI FJ FO FR GB GF GG GI GP GR HU IE IM IS IT JE LI LT LU MC MQ NL NO PL PT RE RU SE SJ SK SM VA
digits.0=ADP AFN ALL BIF BYR CLP COP DJF ESP GNF HUF IDR IQD IRR ISK ITL JPY KMF KPW KRW LAK LBP LUF MGA MGF MMK MRO PKR PYG RWF SLL SOS STD SYP TMM TRL UGX UYI VND VUV XAF XOF XPF YER ZMK ZWD
digits.3=BHD JOD KWD LYD OMR TND
digits.4=CLF UYW
first.fri=MV
first.mon=001 AD AE AI AL AM AN AR AT AU AX AZ BA BE BG BM BN BY CH CL CM CN CR CY CZ DE DK EC EE ES FI FJ FO FR GB GE GF GP GR HR HU IE IT KG KZ LB LI LK LT LU LV MC MD ME MK MN MQ MY NL NO NZ PL RE RO RS RU SE SI SK SM TJ TM TR UA UY UZ VA VN XK
first.sat=AF BH DJ DZ EG IQ IR JO KW LY OM QA SD SY
first.sun=AG AS BD BR BS BT BW BZ CA CO DM DO ET GT GU HK HN ID IL IN IS JM JP KE KH KR LA MH MM MO MT MX MZ NI NP PA PE PH PK PR PT PY SA SG SV TH TT TW UM US VE VI WS YE ZA ZW
hours.H,H=AX BQ CP CZ DK FI ID IS ML NE RU SE SJ SK
hours.H,H,K,h=JP
hours.H,H,h=001 BI BY FO GL HU MG MT MU MV NO PL RW TH TJ TM VN ZW
hours.H,H,h,hB=CF CM LU NP PF SC SM SN TF VA ca-ES fr-CA gl-ES it-CH it-IT
hours.H,H,h,hB,hb=EA IC KG KM LK MA af-ZA es-BR es-ES es-GQ
hours.H,H,h,hb,hB=AC AI BW BZ CC CK CX DG FK GB GG GI GS IE IM IO JE LT MK MN MS NF NG NR NU PN SH SX TA ZA en-IL
hours.H,H,hB=AD AM AO AT AW BE BF BJ BL BR CG CI CV CW DE EE FR GA GF GN GP GW HR IL IT KZ MC MD MF MQ MZ NC NL PM PT RE RO SI SR ST TG TR WF YT ku-SY
hours.H,H,hB,h=AZ BA BG CH GE LI ME RS UA UZ XK
hours.H,H,hB,h,hb=ES GQ
hours.H,H,hB,hb,h=CN LV TL zu-ZA
hours.H,H,hb,hB,h=AF LA
hours.H,hB,H=CD IR
hours.H,hB,hb,H,h=KE MM TZ UG
hours.h,h,H=AS BT DJ ER GH IN LS PG PW SO TO VU WS
hours.h,h,H,hB=AL TD
hours.h,h,H,hB,hb=419 AR BO CL CO CR CU DO EC GT HN KP KR MX NA NI PA PE PR PY SV UY VE
hours.h,h,H,hb,hB=CY GR
hours.h,h,hB,H=BD PK
hours.h,h,hB,hb,H=AE BH DZ EG EH HK IQ JO KW LB LY MO MR OM PH PS QA SA SD SY TN YE ar-001
hours.h,h,hb,H,hB=AG AU BB BM BS CA DM FJ FM GD GM GU GY JM KI KN KY LC LR MH MP MW NZ SB SG SL SS SZ TC TT UM US VC VG VI ZM en-001 en-HK en-MY
hours.h,hB,h,H=hi-IN kn-IN ml-IN te-IN
hours.h,hB,h,H,hb=KH
hours.h,hB,h,hb,H=ta-IN
hours.h,hB,hb,h,H=ET TW gu-IN mr-IN pa-IN
hours.h,hb,hB,h,H=BN MY
sym.arab=٫|٬|٪؜|؜+|؜-|~|أس|×|؉|∞|NaN|:||
sym.arabext=٫|٬|٪|‎+‎|‎-‎|~|×۱۰^|×|؉|∞|NaN|٫||
systems=adlm:𞥐|ahom:𑜰|arab:٠|arabext:۰|bali:᭐|beng:০|bhks:𑱐|brah:𑁦|cakm:𑄶|cham:꩐|deva:०|diak:𑥐|fullwide:０|gara:𐵀|gong:𑶠|gonm:𑵐|gujr:૦|gukh:𖄰|guru:੦|hanidec:〇一二三四五六七八九|hmng:𖭐|hmnp:𞅀|java:꧐|kali:꤀|kawi:𑽐|khmr:០|knda:೦|krai:𖵰|lana:᪀|lanatham:᪐|laoo:໐|latn:0|lepc:᱀|limb:᥆|mathbold:𝟎|mathdbl:𝟘|mathmono:𝟶|mathsanb:𝟬|mathsans:𝟢|mlym:൦|modi:𑙐|mong:᠐|mroo:𖩠|mtei:꯰|mymr:၀|mymrepka:𑛚|mymrpao:𑛐|mymrshan:႐|mymrtlng:꧰|nagm:𞓰|newa:𑑐|nkoo:߀|olck:᱐|onao:𞗱|orya:୦|osma:𐒠|outlined:𜳰|rohg:𐴰|saur:꣐|segment:🯰|shrd:𑇐|sind:𑋰|sinh:෦|sora:𑃰|sund:᮰|sunu:𑯰|takr:𑛀|talu:᧐|tamldec:௦|telu:౦|thai:๐|tibt:༠|tirh:𑓐|tnsa:𖫀|tols:𑷠|vaii:꘠|wara:𑣠|wcho:𞋰
weekend.fri-fri=IR
weekend.fri-sat=BH DZ EG IL IQ JO KW LY OM QA SA SD SY YE
weekend.sat-sun=001
weekend.sun-sun=IN UG
weekend.thu-fri=AF
";
	}
}
