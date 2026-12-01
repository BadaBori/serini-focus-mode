"use strict";

const api = globalThis.browser ?? globalThis.chrome;
const label = document.querySelector("#status");
const retry = document.querySelector("#retry");

function showStatus(reply) {
    const messages = {
        connecting: "Windows 앱에 연결 중이에요.",
        connected: reply.blockedCount > 0
            ? `지금 웹사이트 ${reply.blockedCount}개를 막고 있어요.`
            : "연결됐어요. 지금 막을 사이트가 없어요.",
        disconnected: "Windows 앱을 켜고 옵션에서 브라우저 연결을 확인해 주세요.",
        error: "차단 규칙을 적용할 수 없어요. 브라우저 연결을 확인해 주세요.",
    };
    label.textContent = messages[reply.state] ?? messages.disconnected;
}

async function refresh(reconnect) {
    try {
        showStatus(await api.runtime.sendMessage({ type: "status", reconnect }));
    } catch {
        label.textContent = "Windows 앱 연결을 확인해 주세요.";
    }
}

api.runtime.onMessage.addListener((message, sender) => {
    if (sender.id === api.runtime.id && message?.type === "connection-state") {
        showStatus(message);
    }
});
retry.addEventListener("click", () => refresh(true));
refresh(false);
