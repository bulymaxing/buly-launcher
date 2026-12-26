// Takes reports from BULY and passes them to a Discord channel. The channel's address (HOOK) is a secret of this Worker and is never in the app.
// Nothing is stored or logged here, and the sender's address is used only to count requests.
const MAX = 8 * 1024 * 1024;
const FILES = ['report.txt', 'play_log.txt', 'play_log_previous.txt', 'play_log_errors.txt', 'buly.log', 'cfgGlobal.json'];
const WHY = { crash: 'the game crashed', game: 'after a game', hand: 'sent by hand' };
const say = (status, text) => new Response(text, { status, headers: { 'content-type': 'text/plain; charset=utf-8' } });

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname !== '/report') return say(url.pathname === '/' ? 200 : 404, 'BULY reports');
    if (request.method !== 'POST') return say(405, 'POST only');
    if (request.headers.get('content-type') !== 'application/zip') return say(415, 'a report is a ZIP');
    if (Number(request.headers.get('content-length') || 0) > MAX) return say(413, 'too big');
    const who = request.headers.get('cf-connecting-ip') || 'unknown';
    if (!(await env.ONE.limit({ key: who })).success || !(await env.ALL.limit({ key: 'all' })).success) return say(429, 'too many reports, try later');
    const zip = new Uint8Array(await request.arrayBuffer());
    if (zip.length > MAX) return say(413, 'too big');
    let text; try { text = await report(zip); } catch { text = null; }
    if (!text) return say(400, 'not a BULY report');
    if (!env.HOOK) return say(503, 'not set up yet');
    const why = WHY[url.searchParams.get('why')] || 'report';
    const form = new FormData();
    form.append('payload_json', JSON.stringify({ content: `**BULY: ${why}**\n\`\`\`\n${text}\n\`\`\``, allowed_mentions: { parse: [] } }));
    form.append('files[0]', new Blob([zip], { type: 'application/zip' }), 'BULY_report.zip');
    const answer = await fetch(env.HOOK, { method: 'POST', body: form });
    return answer.ok ? say(200, 'ok') : say(502, 'could not be delivered');
  },
};

// Only a ZIP with exactly the files BULY puts in passes. Returns the start of report.txt.
async function report(zip) {
  const v = new DataView(zip.buffer, zip.byteOffset, zip.length); let end = zip.length - 22;
  while (end >= 0 && v.getUint32(end, true) !== 0x06054b50) if (--end < zip.length - 70000) return null;
  if (end < 0) return null;
  const n = v.getUint16(end + 10, true); let at = v.getUint32(end + 16, true), main = null; const seen = new Set();
  if (n < 1 || n > FILES.length) return null;
  for (let i = 0; i < n; i++) {
    if (v.getUint32(at, true) !== 0x02014b50) return null;
    const name = new TextDecoder().decode(zip.subarray(at + 46, at + 46 + v.getUint16(at + 28, true)));
    if (!FILES.includes(name) || seen.has(name)) return null; seen.add(name);
    if (name === 'report.txt') main = { how: v.getUint16(at + 10, true), size: v.getUint32(at + 20, true), at: v.getUint32(at + 42, true) };
    at += 46 + v.getUint16(at + 28, true) + v.getUint16(at + 30, true) + v.getUint16(at + 32, true);
  }
  if (!main || main.size > 300000 || v.getUint32(main.at, true) !== 0x04034b50) return null;
  const from = main.at + 30 + v.getUint16(main.at + 26, true) + v.getUint16(main.at + 28, true), packed = zip.subarray(from, from + main.size);
  let text = '';
  if (main.how === 0) text = new TextDecoder().decode(packed.subarray(0, 6000));
  else if (main.how === 8) {
    const r = new Blob([packed]).stream().pipeThrough(new DecompressionStream('deflate-raw')).pipeThrough(new TextDecoderStream()).getReader();
    while (text.length < 6000) { const x = await r.read(); if (x.done) break; text += x.value; }
    r.cancel().catch(() => {});
  } else return null;
  if (!/^\uFEFF?BULY report \d{4}-\d\d-\d\d/.test(text)) return null;
  text = text.replace(/\r/g, '').split('\nFILES\n')[0].replace(/`/g, "'").replace(/(https?:\/\/|discord\.gg|www\.)\S*/gi, '<link>').trim();
  return text.length > 1700 ? text.slice(0, 1700) + '\n…' : text;
}
