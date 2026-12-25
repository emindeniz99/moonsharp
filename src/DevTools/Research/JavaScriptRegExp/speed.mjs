// node [--regexp-interpret-all --no-regexp-tier-up | --no-regexp-tier-up] speed.mjs ROUNDS: Speed.cs for V8, which has an interpreter for patterns too
const s_Prose = "The old Smith sold 3 swords for $120 and a Sword of Dawn; mail smith.the-elder@forge.example.com or meet at 2026-12-25, if the return is safe. ".repeat(8);
const s_Json = "{\"name\":\"Iron \\\"Will\\\" Sword\",\"damage\":12.5,\"tags\":[\"sharp\",\"heavy\"],\"sold\":false},".repeat(12);
const s_Code = "if (player.hp < 10 and level_3 > 2.75) then heal(player, 25) else return attack(\"boss\") end\n".repeat(10);
const s_Csv = "sword,12,\"sharp, heavy\",,3.5\n".repeat(20);
const s_Template = "Hello {name}, you have {gold} gold and {gems} gems in <b>your bag</b> and <b>bank</b>. ".repeat(10);
const s_Names = "Éva Żaneta met Łukasz and Ömer in İstanbul, 東京 and Zürich 😀. ".repeat(10);
const cases = [
  ["words", new RegExp("\\w+", 'g'), s_Prose],
  ["literal", new RegExp("return", 'g'), s_Prose],
  ["no-match", new RegExp("dragon", 'g'), s_Prose],
  ["date", new RegExp("(\\d{4})-(\\d{2})-(\\d{2})", 'g'), s_Prose],
  ["email", new RegExp("[\\w.+-]+@[\\w-]+\\.[\\w.-]+", 'g'), s_Prose],
  ["ignore-case", new RegExp("sword of (\\w+)", 'ig'), s_Prose],
  ["keywords", new RegExp("\\b(?:if|else|while|for|return|function)\\b", 'g'), s_Prose],
  ["lookbehind", new RegExp("(?<=\\$)\\d+", 'g'), s_Prose],
  ["strings", new RegExp("\"(?:[^\"\\\\]|\\\\.)*\"", 'g'), s_Json],
  ["tokens", new RegExp("\\s*(?:(\\d+\\.?\\d*)|([A-Za-z_]\\w*)|(\\S))", 'g'), s_Code],
  ["csv", new RegExp("(?:^|,)(?:\"([^\"]*)\"|([^,\\n]*))", 'mg'), s_Csv],
  ["template", new RegExp("\\{(\\w+)\\}", 'g'), s_Template],
  ["lazy", new RegExp("<b>.*?</b>", 'g'), s_Template],
  ["trim", new RegExp("^\\s+|\\s+$", 'g'), "   " + s_Prose + "   "],
  ["number", new RegExp("^-?\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?$", 'g'), "-12345.678e10"],
  ["names", new RegExp("\\p{Lu}\\p{L}+", 'ug'), s_Names],
  ["backtrack", new RegExp("(?:a|ab|b)*c", 'g'), "abababababababab"],
];
const run = (regex, text) => { let count = 0; regex.lastIndex = 0; for (let m; (m = regex.exec(text)); count++) if (m[0] === '') regex.lastIndex++; return count; };
for (const [name, regex, text] of cases) {
  let best = Infinity, passes = 1;
  const count = run(regex, text);
  for (let round = 0; round < +process.argv[2]; round++) {
    const start = process.hrtime.bigint();
    for (let i = 0; i < passes; i++) run(regex, text);
    const seconds = Number(process.hrtime.bigint() - start) / 1e9;
    if (seconds < 0.02) { passes *= seconds < 0.002 ? 8 : 2; round--; continue; }
    best = Math.min(best, seconds / passes * 1e9);
  }
  console.log(`${name}\t${count}\t${best.toFixed(0)}`);
}
