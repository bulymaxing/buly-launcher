"""Posts the poster of a new version to Discord. The webhook address is in the DISCORD_UPDATES secret on GitHub."""
import json, os, re, sys, urllib.error, urllib.request, uuid
here = os.path.dirname(os.path.abspath(__file__)); url = os.environ.get('DISCORD_UPDATES', '').strip()
if not url: print('::warning::The DISCORD_UPDATES secret is missing, nothing was posted.'); sys.exit(0)
if not re.fullmatch(r'https://(ptb\.|canary\.)?discord(app)?\.com/api/webhooks/\d+/[\w-]+', url) and not url.startswith('http://127.0.0.1:'): sys.exit('DISCORD_UPDATES is not a webhook address.')
n = json.load(open(os.path.join(here, 'notes.json'), encoding='utf-8')); v = n['version']
text = f"## BULY {v} is out! \U0001F3D2\nAlready have BULY? Just restart it, it updates itself.\nNew here? <https://github.com/{os.environ.get('GITHUB_REPOSITORY', 'bulymaxing/buly-launcher')}/releases/latest>"
# the picture as an attachment, not in an embed: Discord shows it as large as it can
data = {'username': 'BULY', 'content': text, 'allowed_mentions': {'parse': []}, 'attachments': [{'id': 0, 'filename': f'buly-{v}.png', 'description': ' '.join(n['headline']) + ' ' + ', '.join(t for t, _ in n['items'])}]}
b = uuid.uuid4().hex; e = '\r\n'
body = (f'--{b}{e}Content-Disposition: form-data; name="payload_json"{e}Content-Type: application/json{e}{e}{json.dumps(data)}{e}'
        f'--{b}{e}Content-Disposition: form-data; name="files[0]"; filename="buly-{v}.png"{e}Content-Type: image/png{e}{e}').encode() + open(os.path.join(here, 'banner.png'), 'rb').read() + f'{e}--{b}--{e}'.encode()
q = urllib.request.Request(url, body, {'Content-Type': f'multipart/form-data; boundary={b}', 'User-Agent': 'DiscordBot (BULY, 1.0)'})
try: print('Posted,', urllib.request.urlopen(q, timeout=30).status)
except urllib.error.HTTPError as x: sys.exit(f'Discord answered {x.code}.')
except urllib.error.URLError: sys.exit('Discord does not answer.')
