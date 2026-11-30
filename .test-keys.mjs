// Отправляет нажатия клавиш на живой сайт через CDP и проверяет, что дисплей обновился
const url = process.argv[2];
const newTab = await fetch(`http://127.0.0.1:9223/json/new?${encodeURIComponent(url)}`, { method: "PUT" }).then(r => r.json());
const ws = new WebSocket(newTab.webSocketDebuggerUrl);
let id = 0;
const pending = new Map();
const send = (method, params = {}) => new Promise((resolve) => {
    const msgId = ++id;
    pending.set(msgId, resolve);
    ws.send(JSON.stringify({ id: msgId, method, params }));
});
ws.onmessage = (ev) => {
    const msg = JSON.parse(ev.data);
    if (msg.id && pending.has(msg.id)) { pending.get(msg.id)(msg.result); pending.delete(msg.id); }
};
await new Promise(r => ws.onopen = r);
const wait = ms => new Promise(r => setTimeout(r, ms));

let ready = false;
for (let i = 0; i < 60; i++) {
    const res = await send("Runtime.evaluate", { expression: "!!document.querySelector('.display')", returnByValue: true });
    if (res?.result?.value) { ready = true; break; }
    await wait(500);
}
if (!ready) { console.log("FAIL: приложение не загрузилось"); process.exit(1); }
await wait(500);

const press = async (key, code) => {
    await send("Input.dispatchKeyEvent", { type: "keyDown", key, code, text: key.length === 1 ? key : undefined });
    await send("Input.dispatchKeyEvent", { type: "keyUp", key, code });
};

// печатаем с клавиатуры: 1 2 + 7 Enter
await press("1", "Digit1");
await press("2", "Digit2");
await press("+", "Equal");
await press("7", "Digit7");
await wait(300);
const mid = await send("Runtime.evaluate", { expression: "JSON.stringify({expr: document.querySelector('.expr')?.textContent, display: document.querySelector('.display')?.textContent})", returnByValue: true });
console.log("ПОСЛЕ ВВОДА 12+7:", mid.result.value);
await press("Enter", "Enter");
await wait(300);
const fin = await send("Runtime.evaluate", { expression: "JSON.stringify({expr: document.querySelector('.expr')?.textContent, display: document.querySelector('.display')?.textContent})", returnByValue: true });
console.log("ПОСЛЕ ENTER:", fin.result.value);
process.exit(0);