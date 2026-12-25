// node cases.mjs random|loops COUNT SEED | rules   > FILE
// Writes patterns and inputs with the answers of the V8 of Playwright's Chromium, for "check" of Program.cs. rules: the patterns of rules.mjs, written from the standard.
import { createRequire } from 'node:module';
import { rules } from './rules.mjs';
const { chromium } = createRequire(import.meta.url)('playwright');
const [kind, count = '1000', seed = '1'] = process.argv.slice(2);
let state = BigInt(seed) * 7919n + 1n;
const next = n => { state = (state * 6364136223846793005n + 1442695040888963407n) & 0xFFFFFFFFFFFFFFFFn; return Number((state >> 33n) % BigInt(n)); };
const pick = list => list[next(list.length)];
const escape = s => s.replace(/[^ -}]/g, c => '~' + c.charCodeAt(0).toString(16).padStart(4, '0'));

const patterns = [];
function cases(pattern, flags, inputs) {
  patterns.push([pattern, flags, inputs.flatMap(input => [...new Set([0, next(input.length + 1), input.length])].map(index => [input, index]))]);
}

// Runs in the browser.
function judge(patterns) {
  return patterns.map(([pattern, flags, inputs]) => {
    let regex;
    try { regex = new RegExp(pattern, flags.replace(/[dg]/g, '') + 'd' + (flags.includes('y') ? '' : 'g')); } catch { return ['E']; }
    return ['ok', ...inputs.map(([input, index]) => {
      regex.lastIndex = index;
      const m = regex.exec(input);
      return m ? m.indices.map(p => p ? p.join(',') : '-').join(';') : 'N';
    })];
  });
}

const letters = ['a', 'b', 'c', 'A', 'B', '1', ' ', '\n', '_', 'é', 'É', 'ſ', 's', 'S', 'K', 'k', 'ß', 'ẞ', 'Σ', 'σ', 'ς', 'İ', 'ı', '\u2028', '😀', '😁', '𐐀', '𐐨', '\ud83d', '\ude00', '👨‍👩‍👧', '🇹🇷', '👍🏽', '٣', '日'];
const common = ['a', 'b', 'c', 'a', 'b', 'A', '1', ' '];
const letter = () => next(4) ? pick(common) : pick(letters);
const string = () => Array.from({ length: next(9) }, letter).join('');
const properties = ['L', 'Lu', 'Ll', 'N', 'P', 'Script=Greek', 'scx=Deva', 'Alphabetic', 'White_Space', 'Any', 'ASCII', 'Emoji', 'gc=Nd', 'Uppercase', 'sc=Latin', 'Assigned', 'Cn'];
const stringProperties = ['RGI_Emoji', 'Emoji_Keycap_Sequence', 'Basic_Emoji', 'RGI_Emoji_Flag_Sequence', 'RGI_Emoji_ZWJ_Sequence'];

let unicode, sets, named, groups;
const classEscape = () => next(4) || !unicode ? '\\' + pick([...'dDsSwW']) : `\\${pick('pP')}{${pick(properties)}}`;
function charClass(depth) {
  let body = next(3) ? '' : '^';
  if (sets && next(2)) {
    const operand = () => { switch (next(5)) {
      case 0: return depth > 0 ? charClass(depth - 1) : letter();
      case 1: return `\\q{${Array.from({ length: 1 + next(3) }, () => string().replace(/[^\w]/g, '')).join('|')}}`;
      case 2: return next(3) ? classEscape() : `\\p{${pick(stringProperties)}}`;
      default: return `[${letter()}${pick(['a-c', 'A-Z', 'b', ''])}]`; } };
    const op = pick(['--', '&&', '']);
    return `[${body}${operand()}${op}${operand()}${next(3) ? '' : op + operand()}]`;
  }
  for (let i = next(4); i >= 0; i--) switch (next(5)) {
    case 0: body += classEscape(); break;
    case 1: { const a = letter(), b = letter(); body += a + '-' + b; break; }
    case 2: body += pick(['a-c', '0-9', 'A-Z', '\\b', '\\n', '\\u0061', '\\-']); break;
    default: body += letter(); }
  return `[${body}]`;
}
function atom(depth) {
  const n = next(depth > 0 ? 20 : 9);
  if (n < 5) return letter();
  if (n === 5) return '.';
  if (n === 6) return classEscape();
  if (n < 9) return charClass(2);
  if (n < 12) { groups++; return `(${choice(depth - 1)})`; }
  if (n === 12) { const name = pick(['x', 'y', 'z']); named.push(name); groups++; return `(?<${name}>${choice(depth - 1)})`; }
  if (n === 13 && named.length) return `\\k<${pick(named)}>`;
  if (n === 14) return `\\${1 + next(groups + 1)}`;
  if (n === 15) return `(?${pick(['=', '!', '<=', '<!'])}${choice(depth - 1)})`;
  if (n === 16) return `(?${pick(['i', 's', 'm', '-i', 'i-s', 'ms', '-ims'])}:${choice(depth - 1)})`;
  if (n === 17) return pick(['^', '$', '\\b', '\\B']);
  return `(?:${choice(depth - 1)})`;
}
const quantifier = () => next(3) ? '' : pick(['*', '+', '?', '{2}', '{0,2}', '{1,}', '{2,3}', '{0}', '{1}']) + (next(3) ? '' : '?');
const sequence = depth => Array.from({ length: next(4) }, () => atom(depth) + quantifier()).join('');
const choice = depth => Array.from({ length: next(3) ? 1 : 1 + next(3) }, () => sequence(depth)).join('|');

// Text that is likely to match: letters of the pattern itself
function near(pattern) {
  const own = [...pattern].filter(c => !/[\\^$.*+?()[\]{}|]/.test(c));
  return Array.from({ length: next(12) }, () => own.length && next(3) ? pick(own) : letter()).join('');
}

if (kind === 'rules') for (const [pattern, flags, ...inputs] of rules) for (const f of flags.split(' ')) cases(pattern, f.replace('-', ''), inputs);
else if (kind === 'loops') for (let i = 0; i < +count; i++) {
  // Few letters, many loops of alternatives and ends of lines: what the compiler does about ways back that cannot help.
  const set = () => pick(['a', 'b', 'c', '[ab]', '[^a]', '[^ab]', '[bc]', '.', '\\w', '[^c\\n]', '\\n', '😀', '[a😀]', '(a)', '(?:)', '(?=b)', '\\b', '(?<=a)']);
  const word = () => Array.from({ length: 1 + next(3) }, () => set() + (next(3) ? '' : pick(['*', '+', '?', '*?', '+?', '{1,2}', '{2}', '{0,2}?']))).join('');
  const loop = d => `(${pick(['?:', '?:', ''])}${Array.from({ length: 1 + next(4) }, () => next(5) || !d ? (next(2) ? set() : word()) : loop(d - 1)).join('|')})${pick(['*', '+', '*?', '+?', '{1,}', '{0,3}', '{2,}', ''])}`;
  const pattern = pick(['', '^', '', 'a']) + (next(3) ? '' : word()) + loop(2) + pick(['', '$', 'b', 'a', 'c$', '\\n', '$|b', '[^a]', '\\1', '(?=c)', '\\b']) + (next(3) ? '' : loop(1) + pick(['', '$', 'c']));
  cases(pattern, pick(['', 'u', 'v']) + pick(['', 'm', 's', 'i', 'y']), Array.from({ length: 5 }, () => Array.from({ length: next(8) }, () => pick(['a', 'a', 'b', 'b', 'c', '\n', 'A', '😀', ' '])).join('')));
}
else for (let i = 0; i < +count; i++) {
  const mode = next(3);
  unicode = mode > 0; sets = mode === 2; named = []; groups = 0;
  let pattern = choice(3);
  if (next(12) === 0) { const at = next(pattern.length + 1); pattern = pattern.slice(0, at) + pick([...'()[]{}\\*?|-^&,']) + pattern.slice(at + next(2)); }
  const flags = ['', 'u', 'v'][mode] + [...'imsy'].filter(() => !next(3)).join('');
  cases(pattern, flags, [near(pattern), near(pattern), near(pattern) + near(pattern), string()]);
}
let browser = await chromium.launch(), page = await browser.newPage(), lost = 0;
console.error('Chromium ' + browser.version());
for (let i = 0; i < patterns.length; i += 100) {
  const part = patterns.slice(i, i + 100), out = [];
  let answers, timer;
  try {
    answers = await Promise.race([page.evaluate(judge, part), new Promise((_, no) => { timer = setTimeout(() => no(new Error('slow')), 4000); })]);
  } catch { // a pattern that takes V8 for ever
    lost += part.length;
    await browser.close();
    browser = await chromium.launch();
    page = await browser.newPage();
    continue;
  } finally { clearTimeout(timer); }
  part.forEach(([pattern, flags, inputs], k) => {
    out.push(['P', escape(pattern), flags, answers[k][0]].join('\t'));
    if (answers[k].length > 1) inputs.forEach(([input, index], n) => out.push(['I', index, escape(input), answers[k][n + 1]].join('\t')));
  });
  process.stdout.write(out.join('\n') + '\n');
}
await browser.close();
if (lost) console.error(`${lost} patterns without an answer`);
