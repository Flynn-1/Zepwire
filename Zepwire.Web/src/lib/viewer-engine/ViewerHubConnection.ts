/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */

import * as UI from "./UI";
import { ViewerApp } from "./App";
import { CursorInfo } from "./Models/CursorInfo";
import { RemoteControlMode } from "./Enums/RemoteControlMode";
import { ShowToast } from "./UI";
import { WindowsSession } from "./Models/WindowsSession";
import { DtoType } from "./Enums/DtoType";
import { ChunkDto } from "./DtoChunker";
import { ProcessStream } from "./CaptureProcessor";
import { HubConnectionState } from "./Enums/HubConnectionState";
import { StreamingState } from "./Models/StreamingState";
import { Result } from "./Models/Result";
import { RemoteControlViewerOptions } from "./Interfaces/Dtos";
import { GetSettings, SetSettings } from "./SettingsService";
import { HubConnectionBuilder, LogLevel, HubConnection } from "@microsoft/signalr";
import { MessagePackHubProtocol } from "@microsoft/signalr-protocol-msgpack";
import { encode } from "@msgpack/msgpack";
import { scrubSensitiveUrlParams } from "../urlSecurity";

function pemToDer(pem: string): ArrayBuffer {
    const base64 = pem.replace(/-----BEGIN [^-]+-----/g, "").replace(/-----END [^-]+-----/g, "").replace(/\s+/g, "");
    const binary = atob(base64);
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i++) {
        bytes[i] = binary.charCodeAt(i);
    }
    return bytes.buffer;
}

function arrayBufferToBase64(buffer: ArrayBuffer): string {
    const bytes = new Uint8Array(buffer);
    let binary = "";
    for (let i = 0; i < bytes.length; i++) {
        binary += String.fromCharCode(bytes[i]);
    }
    return btoa(binary);
}

export class ViewerHubConnection {
    Connection: HubConnection;
    PartialCaptureFrames: Uint8Array[] = [];

    // Base URL of the instance hosting this session's live stream.
    // Empty means same-origin (single-instance deployments).
    private _hubBaseUrl = "";
    private _redirectCount = 0;

    Connect() {
        this.InitChatBridge();

        if (this.Connection) {
            this.Connection.stop();
        }

        this.Connection = new HubConnectionBuilder()
            .withUrl(`${this._hubBaseUrl}/hubs/viewer`)
            .withHubProtocol(new MessagePackHubProtocol())
            .withAutomaticReconnect({
                nextRetryDelayInMilliseconds: (retryContext) => {
                    const delays = [0, 2000, 5000, 10000, 30000];
                    return delays[Math.min(retryContext.previousRetryCount, delays.length - 1)];
                }
            })
            .configureLogging(LogLevel.Warning)
            .build();

        this.ApplyMessageHandlers(this.Connection);

        this.Connection.onreconnected(() => {
            UI.SetStatusMessage("Reconnected. Re-joining session...");
            this.JoinSession();
        });

        this.Connection.start().then(async () => {
            this.JoinSession();
        }).catch(err => {
            console.error(err.toString());
            console.log("Connection closed.");
            UI.SetStatusMessage(`Connection error: ${err.message}`);
            UI.ToggleConnectUI(true);
        });

        this.Connection.onclose(() => {
            if (!UI.StatusMessage.innerText) {
                UI.SetStatusMessage("Connection closed.");
            }
            UI.ToggleConnectUI(true);
        });
    }

    // After (re)connecting, make sure we are on the instance that owns the
    // live stream for this session; the byte stream cannot cross instances.
    private async JoinSession() {
        try {
            const ownerUrl = await this.Connection.invoke<string>("GetStreamOwnerUrl", ViewerApp.SessionId);
            if (ownerUrl && this._redirectCount < 2) {
                const ownerOrigin = new URL(ownerUrl).origin;
                if (ownerOrigin !== window.location.origin && ownerOrigin !== this._hubBaseUrl) {
                    this._redirectCount++;
                    this.ReconnectToOwner(ownerOrigin);
                    return;
                }
            }
        } catch (e) {
            console.warn("Stream owner check failed; joining on current instance.", e);
        }

        this._redirectCount = 0;
        await this.ProbeRelays();
        this.SendScreenCastRequestToDevice();
    }

    // Measures round-trip latency to each registered media relay and reports
    // the results so the server can assign the lowest-latency relay (plus
    // load) for this session. No-op when no relays are configured.
    private async ProbeRelays() {
        try {
            const candidates = await this.Connection.invoke<string[]>("GetRelayCandidates");
            if (!candidates || candidates.length === 0) {
                return;
            }

            const rtts: Record<string, number> = {};
            await Promise.all(candidates.map(async (url) => {
                const start = performance.now();
                try {
                    const controller = new AbortController();
                    const timeout = setTimeout(() => controller.abort(), 2000);
                    const res = await fetch(`${url.replace(/\/$/, "")}/ping`, { signal: controller.signal });
                    clearTimeout(timeout);
                    if (res.ok) {
                        rtts[url] = Math.round(performance.now() - start);
                    }
                } catch {
                    // Unreachable relay — simply omitted from the report.
                }
            }));

            if (Object.keys(rtts).length > 0) {
                await this.Connection.invoke("ReportRelayLatencies", ViewerApp.SessionId, rtts);
            }
        } catch (e) {
            console.warn("Relay probe failed; joining without relay assignment.", e);
        }
    }

    private ReconnectToOwner(ownerUrl: string) {
        this._hubBaseUrl = ownerUrl;
        UI.SetStatusMessage("Connecting to session host...");
        this.Connect();
    }

    async ChangeWindowsSession(sessionID: number) {
        if (ViewerApp.Mode == RemoteControlMode.Unattended) {
            await this.Connection.invoke("ChangeWindowsSession", sessionID);
        }
    }

    async SetCaptureEngine(engine: string): Promise<void> {
        try {
            await this.Connection.invoke("SetCaptureEngine", engine);
        } catch (e) {
            console.error("Error while switching capture engine.", e);
        }
    }

    async SetVideoCodec(codec: string): Promise<void> {
        try {
            await this.Connection.invoke("SetVideoCodec", codec);
        } catch (e) {
            console.error("Error while switching video codec.", e);
        }
    }

    async GetRemoteControlViewerOptions(): Promise<RemoteControlViewerOptions> {
        const settings = GetSettings();

        try {
            const rawOptions = await this.Connection.invoke<Record<string, unknown>>("GetViewerOptions");
            const shouldRecord = Boolean(rawOptions?.ShouldRecordSession ?? rawOptions?.shouldRecordSession ?? false);
            const platform = String(rawOptions?.Platform ?? rawOptions?.platform ?? "");
            settings.ViewerOptions = {
                ShouldRecordSession: shouldRecord,
                Platform: platform
            };
            SetSettings(settings);
            if (platform) {
                UI.ApplyPlatformAdjustments(platform);
            }
            return settings.ViewerOptions;
        }
        catch (e) {
            console.error("Error while getting viewer options from server.", e);
            return settings.ViewerOptions;
        }
    }

    private _lastToolLaunchTime: Record<string, number> = {};

    async LaunchDiagnosticTool(toolName: string, asSystem: boolean = false) {
        if (this.Connection?.state != HubConnectionState.Connected) {
            UI.ShowToast("Not connected to remote desktop.");
            return;
        }

        const now = Date.now();
        if (this._lastToolLaunchTime[toolName] && (now - this._lastToolLaunchTime[toolName] < 1500)) {
            console.log(`Ignoring duplicate launch request for ${toolName} within cooldown`);
            return;
        }
        this._lastToolLaunchTime[toolName] = now;

        try {
            const result = await this.Connection.invoke<Result>("LaunchDiagnosticTool", toolName, asSystem);
            const isSuccess = result?.IsSuccess ?? (result as any)?.isSuccess ?? true;
            const reason = result?.Reason ?? (result as any)?.reason;
            if (!isSuccess) {
                UI.ShowToast(`Launch error: ${reason || "Failed to launch tool"}`);
            }
        } catch (e) {
            console.error("Error launching diagnostic tool.", e);
            UI.ShowToast(`Error launching ${toolName}.`);
        }
    }

    async RebootDevice() {
        if (this.Connection?.state != HubConnectionState.Connected) {
            return;
        }

        try {
            const result = await this.Connection.invoke<Result>("RebootDevice");
            const isSuccess = result?.IsSuccess ?? (result as any)?.isSuccess ?? true;
            const reason = result?.Reason ?? (result as any)?.reason;
            if (!isSuccess) {
                UI.ShowToast(`Reboot error: ${reason || "Failed to reboot"}`);
            } else {
                UI.ShowToast("Reboot command sent to remote device.");
            }
        } catch (e) {
            console.error("Error rebooting device.", e);
        }
    }

    async InvokeCtrlAltDel() {
        if (this.Connection?.state != HubConnectionState.Connected) {
            return;
        }

        await this.Connection.invoke("InvokeCtrlAltDel");
    }

    async SendDtoToClient<T>(dto: T, type: DtoType): Promise<void> {

        if (this.Connection?.state != HubConnectionState.Connected) {
            return;
        }

        const chunks = ChunkDto(dto, type);

        for (let i = 0; i < chunks.length; i++) {
            const chunk = encode(chunks[i]);
            await this.Connection.invoke("SendDtoToClient", chunk);
        }
    }

    // Subject is an interface that comes from the SignalR library.
    // But we can't use the TypeScript library like we would in
    // React/Vue, so we have to use "any" here.  This won't be an
    // issue when we rewrite the front-end.
    async SendRecordingChunks(subject: any) {
        await this.Connection.send("StoreSessionRecording", subject);
    }

    async SendScreenCastRequestToDevice() {
        const result = await this.Connection.invoke<Result>(
            "SendScreenCastRequestToDevice",
            ViewerApp.SessionId,
            ViewerApp.AccessKey,
            ViewerApp.RequesterName);

        const isSuccess = result?.IsSuccess ?? (result as any)?.isSuccess ?? false;
        const reason = result?.Reason ?? (result as any)?.reason;
        if (!isSuccess) {
            this.Connection.stop();
            UI.SetStatusMessage(reason || "Screen cast request failed");
            return;
        }

        const viewerOptions = await this.GetRemoteControlViewerOptions();

        const streamingState = new StreamingState();
        ProcessStream(streamingState);

        if (viewerOptions.ShouldRecordSession) {
            ViewerApp.SessionRecorder.Start();
        }

        // Media relay assigned: stream via the relay WebSocket (optionally
        // end-to-end encrypted) instead of through the server.
        const relayUrl = (result as any)?.RelayUrl ?? (result as any)?.relayUrl;
        const relayToken = (result as any)?.RelayToken ?? (result as any)?.relayToken;
        if (relayUrl && relayToken) {
            const mediaPublicKeyPem = (result as any)?.MediaPublicKeyPem ?? (result as any)?.mediaPublicKeyPem;
            this.ConnectRelayMedia(relayUrl, relayToken, mediaPublicKeyPem, streamingState);
            return;
        }

        this.Connection.stream("GetDesktopStream")
            .subscribe({
                next: (chunk: Uint8Array) => {
                    streamingState.ReceivedChunks.push(chunk);
                },
                complete: () => {
                    streamingState.StreamEnded = true;
                    if (!UI.StatusMessage.innerText) {
                        UI.SetStatusMessage("Stream ended.");
                    }
                    ViewerApp.SessionRecorder.Stop();
                    UI.ToggleConnectUI(true);
                },
                error: (err) => {
                    console.warn(err);
                    streamingState.StreamEnded = true;
                    if (!UI.StatusMessage.innerText) {
                        UI.SetStatusMessage("Stream ended.");
                    }
                    ViewerApp.SessionRecorder.Stop();
                    UI.ToggleConnectUI(true);
                },
            });

    }

    // Connects the media WebSocket to the assigned relay. When the desktop
    // supplied an RSA public key, generates an AES-256 session key, wraps it
    // with RSA-OAEP-SHA256, and sends it via the server; frames prefixed
    // 0x01 are then decrypted locally (0x00 = plain).
    private async ConnectRelayMedia(relayUrl: string, relayToken: string, mediaPublicKeyPem: string | undefined, streamingState: StreamingState) {
        let aesKey: CryptoKey | null = null;

        if (mediaPublicKeyPem) {
            try {
                aesKey = await crypto.subtle.generateKey({ name: "AES-GCM", length: 256 }, true, ["encrypt", "decrypt"]);
                const rawKey = await crypto.subtle.exportKey("raw", aesKey);
                const der = pemToDer(mediaPublicKeyPem);
                const rsaKey = await crypto.subtle.importKey(
                    "spki", der, { name: "RSA-OAEP", hash: "SHA-256" }, false, ["encrypt"]);
                const wrapped = await crypto.subtle.encrypt({ name: "RSA-OAEP" }, rsaKey, rawKey);
                await this.Connection.invoke("SendWrappedMediaKey", ViewerApp.SessionId, arrayBufferToBase64(wrapped));
            } catch (e) {
                console.warn("Media key exchange failed; expecting plain frames.", e);
                aesKey = null;
            }
        }

        const wsUrl = `${relayUrl.replace(/\/$/, "")}/ws/${relayToken}`;
        const socket = new WebSocket(wsUrl);
        socket.binaryType = "arraybuffer";

        socket.onmessage = async (event) => {
            const frame = new Uint8Array(event.data as ArrayBuffer);
            if (frame.length === 0) {
                return;
            }

            try {
                if (frame[0] === 0x01 && aesKey) {
                    const nonce = frame.subarray(1, 13);
                    const cipherAndTag = frame.subarray(13);
                    const plain = await crypto.subtle.decrypt({ name: "AES-GCM", iv: nonce }, aesKey, cipherAndTag);
                    streamingState.ReceivedChunks.push(new Uint8Array(plain));
                } else {
                    streamingState.ReceivedChunks.push(frame.subarray(1));
                }
            } catch (e) {
                console.warn("Failed to process relay media frame.", e);
            }
        };

        socket.onclose = () => {
            streamingState.StreamEnded = true;
            if (!UI.StatusMessage.innerText) {
                UI.SetStatusMessage("Stream ended.");
            }
            ViewerApp.SessionRecorder.Stop();
            UI.ToggleConnectUI(true);
        };

        socket.onerror = (err) => {
            console.warn("Relay media socket error.", err);
        };
    }


    private ApplyMessageHandlers(hubConnection) {
        hubConnection.on("SendDtoToViewer", async (dto: ArrayBuffer) => {
            await ViewerApp.DtoMessageHandler.ParseBinaryMessage(dto);
        });

        hubConnection.on("ConnectionFailed", () => {
            UI.ConnectButton.removeAttribute("disabled");
            UI.ConnectButton.innerText = "Connect";
            UI.SetStatusMessage("Connection failed or was denied.");
            ShowToast("Connection failed.  Please reconnect.");
            this.Connection.stop();
        });
        hubConnection.on("ReconnectFailed", () => {
            UI.ConnectButton.removeAttribute("disabled");
            UI.ConnectButton.innerText = "Connect";
            UI.SetStatusMessage("Unable to reconnect.");
            ShowToast("Unable to reconnect.");
            this.Connection.stop();
        });
        hubConnection.on("ConnectionRequestDenied", () => {
            UI.ConnectButton.innerText = "Connect";
            this.Connection.stop();
            UI.SetStatusMessage("Connection request denied.");
            ShowToast("Connection request denied.");
        });
        hubConnection.on("ViewerRemoved", () => {
            UI.ConnectButton.removeAttribute("disabled");
            UI.ConnectButton.innerText = "Connect";
            UI.SetStatusMessage("The session was stopped by your partner.");
            ShowToast("Session ended");
            this.Connection.stop();
        });
        hubConnection.on("ScreenCasterDisconnected", () => {
            UI.SetStatusMessage("The host has disconnected.");
            this.Connection.stop();
        });
        hubConnection.on("RelaunchedScreenCasterReady", (newSessionId: string, newAccessKey: string) => {
            const safeSessionId = encodeURIComponent(newSessionId);
            const safeAccessKey = encodeURIComponent(newAccessKey);
            const safeViewOnly = encodeURIComponent(String(ViewerApp.ViewOnlyMode));
            const newUrl =
                `${location.origin}${location.pathname}` +
                `?mode=Unattended&sessionId=${safeSessionId}&viewOnly=${safeViewOnly}#accessKey=${safeAccessKey}`;
            window.history.replaceState(null, "", newUrl);
            ViewerApp.SessionId = newSessionId;
            ViewerApp.AccessKey = newAccessKey;
            scrubSensitiveUrlParams(["accessKey", "otp"]);
            this.SendScreenCastRequestToDevice();
        });

        hubConnection.on("Reconnecting", () => {
            UI.SetStatusMessage("Reconnecting");
            ShowToast("Reconnecting");
        });

        hubConnection.on("StreamRedirect", (ownerUrl: string) => {
            if (this._redirectCount < 2) {
                this._redirectCount++;
                this.ReconnectToOwner(ownerUrl);
            }
        });

        hubConnection.on("CursorChange", (cursor: CursorInfo) => {
            UI.UpdateCursor(cursor.ImageBytes, cursor.HotSpot.X, cursor.HotSpot.Y, cursor.CssOverride);
        });

        hubConnection.on("ShowMessage", (message: string) => {
            ShowToast(message);
            UI.SetStatusMessage(message);
        });
        hubConnection.on("WindowsSessions", (windowsSessions: Array<WindowsSession>) => {
            UI.UpdateWindowsSessions(windowsSessions);
        });
        hubConnection.on("PingViewer", () => "Pong");

        // End-user chat replies arrive here; forward them to the embedding
        // shell (RemoteControlView) which renders the chat panel. The
        // viewer engine itself has no chat UI.
        hubConnection.on("ChatReceived", (deviceId: string, deviceName: string, messageText: string, disconnected: boolean) => {
            if (window.parent !== window) {
                window.parent.postMessage(
                    { type: "zepwire-chat-received", deviceId, deviceName, messageText, disconnected },
                    window.location.origin);
            }
        });
    }

    // Listens for chat send requests from the embedding shell and forwards
    // them to the hub. Same-origin only; no-op when opened standalone.
    InitChatBridge() {
        window.addEventListener("message", (event: MessageEvent) => {
            if (event.origin !== window.location.origin || window.parent === window) {
                return;
            }
            const data = event.data as { type?: string; deviceId?: string; text?: string } | null;
            if (!data || typeof data !== "object") {
                return;
            }
            if (data.type === "zepwire-chat-send" && data.deviceId && data.text) {
                this.Connection?.invoke("SendChat", data.deviceId, data.text, false)
                    .catch((err: unknown) => console.error("Failed to send chat message:", err));
            } else if (data.type === "zepwire-chat-disconnect" && data.deviceId) {
                this.Connection?.invoke("SendChat", data.deviceId, "", true)
                    .catch((err: unknown) => console.error("Failed to send chat disconnect:", err));
            }
        });
    }
}
