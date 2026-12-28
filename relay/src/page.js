const escape = text => text.replace(/[&<>"]/g, mark => `&#${mark.charCodeAt(0)};`);

export function joinPage(host, nonce) {
  return `<!doctype html>
<html lang="en">
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>Join ${escape(host)} with Duet</title>
<style nonce="${nonce}">
  :root { color-scheme: light dark; --page: #f3f5f8; --card: #fff; --text: #171b22; --muted: #5a6472; --line: #d5dbe3; --accent: #2457d6; --on: #fff }
  @media (prefers-color-scheme: dark) { :root { --page: #101318; --card: #191d24; --text: #edf0f4; --muted: #9aa5b4; --line: #2c333e; --accent: #8fb0ff; --on: #0d1524 } }
  * { box-sizing: border-box }
  body { margin: 0; min-height: 100vh; display: grid; place-items: center; padding: 24px; background: var(--page); color: var(--text); font: 16px/1.5 "Segoe UI Variable Text", "Segoe UI", Roboto, system-ui, sans-serif }
  main { width: 100%; max-width: 440px; padding: 32px; background: var(--card); border: 1px solid var(--line); border-radius: 16px }
  h1 { margin: 0 0 8px; font-size: 24px; line-height: 1.25; font-weight: 600; text-wrap: balance }
  p { margin: 0 0 16px; color: var(--muted) }
  .open { display: block; padding: 14px 20px; border-radius: 10px; background: var(--accent); color: var(--on); font-weight: 600; text-align: center; text-decoration: none }
  ol { margin: 24px 0 0; padding: 24px 0 0 20px; border-top: 1px solid var(--line); color: var(--muted) }
  li + li { margin-top: 8px }
  li a, button { color: var(--accent) }
  button { padding: 0; border: 0; background: none; font: inherit; text-decoration: underline; cursor: pointer }
  a:focus-visible, button:focus-visible { outline: 3px solid var(--accent); outline-offset: 3px; border-radius: 6px }
  [hidden] { display: none }
</style>
<main>
  <div id="invited">
    <h1>You're invited to use Duet anywhere</h1>
    <p>Connect your PC and phone through ${escape(host)} when they are on different networks. This link is valid for one day and works once.</p>
    <a class="open" id="open" href="#">Open in Duet</a>
    <ol>
      <li>Open this link on your PC. Your paired phone joins automatically.</li>
      <li><a href="https://github.com/Project-Graphite/duet/releases/latest">Install Duet</a> if needed, pair your phone, then return here.</li>
      <li>If nothing opens, <button id="copy" type="button">copy the link</button> and paste it in Duet under Settings, then Use Duet anywhere.</li>
    </ol>
  </div>
  <div id="empty" hidden>
    <h1>This link is incomplete</h1>
    <p>Ask the person who invited you to send the whole link again.</p>
  </div>
</main>
<script nonce="${nonce}">
  const link = location.href;
  const complete = /^#[\\w-]{22}$/.test(location.hash);
  document.getElementById('invited').hidden = !complete;
  document.getElementById('empty').hidden = complete;
  document.getElementById('open').href = 'duet://join/' + location.host + location.hash;
  document.getElementById('copy').onclick = async event => {
    await navigator.clipboard.writeText(link);
    event.target.textContent = 'link copied';
  };
</script>
</html>
`;
}
