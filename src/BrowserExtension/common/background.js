"use strict";

const api = globalThis.browser ?? globalThis.chrome;
const hostName = "com.serinifocus.websites";
const reconnectAlarm = "focus-mode-reconnect";
const sessionRuleId = 1;
let connection = null;
let activeDomains = [];
let state = "connecting";
let pendingRules = Promise.resolve();

function reportState(next) {
    state = next;
    void api.runtime.sendMessage({ type: "connection-state", state, blockedCount: activeDomains.length }).catch(() => {});
}

function isDomain(value) {
    return typeof value === "string" && value.length <= 253 &&
        /^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/.test(value);
}

function isBlocked(url, domains) {
    if (typeof url !== "string") {
        return false;
    }
    try {
        const page = new URL(url);
        const host = page.hostname.toLowerCase().replace(/\.$/, "");
        return (page.protocol === "http:" || page.protocol === "https:") &&
            domains.some(domain => host === domain || host.endsWith("." + domain));
    } catch {
        return false;
    }
}

async function coverOpenTabs(domains) {
    const tabs = await api.tabs.query({});
    const matching = tabs.filter(tab => tab.id !== undefined && isBlocked(tab.url, domains));
    await Promise.allSettled(matching.map(tab => coverTab(tab.id, tab.url)));
}

async function coverTab(tabId, expectedUrl) {
    const current = await api.tabs.get(tabId);
    if (current.url === expectedUrl && (!current.pendingUrl || current.pendingUrl === expectedUrl) &&
        isBlocked(current.url, activeDomains)) {
        await api.tabs.update(tabId, { url: api.runtime.getURL("blocked.html") });
    }
}

function applySnapshot(domains, connected) {
    pendingRules = pendingRules.then(async () => {
        const newlyBlocked = domains.filter(domain => !activeDomains.includes(domain));
        const rules = domains.length === 0 ? [] : [{
            id: sessionRuleId,
            priority: 1,
            action: { type: "block" },
            condition: { requestDomains: domains, resourceTypes: ["main_frame"] },
        }];
        await api.declarativeNetRequest.updateSessionRules({
            removeRuleIds: [sessionRuleId],
            addRules: rules,
        });
        activeDomains = domains;
        reportState(connected ? "connected" : "disconnected");
        if (newlyBlocked.length > 0) {
            await coverOpenTabs(newlyBlocked);
        }
    }).catch(() => {
        reportState("error");
    });
}

function reconnectLater() {
    api.alarms.create(reconnectAlarm, { delayInMinutes: 0.5 });
}

function connect() {
    if (connection !== null) {
        return;
    }
    reportState("connecting");
    try {
        const port = api.runtime.connectNative(hostName);
        connection = port;
        port.onMessage.addListener(message => {
            if (port === connection && Array.isArray(message?.domains) && message.domains.every(isDomain)) {
                applySnapshot([...new Set(message.domains)], true);
            }
        });
        port.onDisconnect.addListener(() => {
            void api.runtime.lastError;
            if (port === connection) {
                connection = null;
                applySnapshot([], false);
                reconnectLater();
            }
        });
    } catch {
        applySnapshot([], false);
        reconnectLater();
    }
}

api.alarms.onAlarm.addListener(alarm => {
    if (alarm.name === reconnectAlarm) {
        connect();
    }
});
api.tabs.onUpdated.addListener((tabId, change) => {
    if (isBlocked(change.url, activeDomains)) {
        void coverTab(tabId, change.url).catch(() => {});
    }
});
api.runtime.onMessage.addListener((message, sender, respond) => {
    if (sender.id !== api.runtime.id || message?.type !== "status") {
        return;
    }
    if (message.reconnect) {
        if (state === "error" && connection !== null) {
            const previous = connection;
            connection = null;
            previous.disconnect();
        }
        connect();
    }
    respond({ state, blockedCount: activeDomains.length });
});
api.runtime.onStartup.addListener(connect);
api.runtime.onInstalled.addListener(connect);
connect();
