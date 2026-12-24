/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable no-var */


import { ViewerApp } from "./App";
import { ConvertUInt8ArrayToBase64 } from "./Utilities";
import { WindowsSession } from "./Models/WindowsSession";
import { WindowsSessionType } from "./Enums/WindowsSessionType";
import { RemoteControlMode } from "./Enums/RemoteControlMode";
import { SessionMetricsDto } from "./Interfaces/Dtos";

export var AudioButton = document.getElementById("audioButton") as HTMLButtonElement;
export var MenuButton = document.getElementById("menuButton") as HTMLButtonElement;
export var MenuFrame = document.getElementById("menuFrame") as HTMLDivElement;
export var SessionIDInput = document.getElementById("sessionIDInput") as HTMLInputElement;
export var ConnectButton = document.getElementById("connectButton") as HTMLButtonElement;
export var RequesterNameInput = document.getElementById("nameInput") as HTMLInputElement;
export var StatusMessage = document.getElementById("statusMessage") as HTMLDivElement;
export var ScreenViewer = document.getElementById("screenViewer") as HTMLCanvasElement;
export var ScreenViewerWrapper = document.getElementById("screenViewerWrapper") as HTMLDivElement;
export var Screen2DContext = ScreenViewer ? ScreenViewer.getContext("2d") : null;
export var PopupMenus = document.querySelectorAll(".popup-menu");
export var ConnectBox = document.getElementById("connectBox") as HTMLDivElement;
export var ConnectHeader = document.getElementById("connectHeader") as HTMLHeadingElement;
export var ConnectForm = document.getElementById("connectForm") as HTMLFormElement;
export var ScreenSelectMenu = document.getElementById("screenSelectMenu") as HTMLDivElement;
export var ChangeScreenButton = document.getElementById("changeScreenButton") as HTMLButtonElement;
export var FitToScreenButton = document.getElementById("fitToScreenButton") as HTMLButtonElement;
export var BlockInputButton = document.getElementById("blockInputButton") as HTMLButtonElement;
export var DisconnectButton = document.getElementById("disconnectButton") as HTMLButtonElement;
export var FileTransferInput = document.getElementById("fileTransferInput") as HTMLInputElement;
export var FileTransferProgress = document.getElementById("fileTransferProgress") as HTMLProgressElement;
export var FileTransferNameSpan = document.getElementById("fileTransferNameSpan") as HTMLSpanElement;
export var KeyboardButton = document.getElementById("keyboardButton") as HTMLButtonElement;
export var InviteButton = document.getElementById("inviteButton") as HTMLButtonElement;
export var FileTransferButton = document.getElementById("fileTransferButton") as HTMLButtonElement;
export var FileTransferMenu = document.getElementById("fileTransferMenu") as HTMLDivElement;
export var FileUploadButtton = document.getElementById("fileUploadButton") as HTMLButtonElement;
export var FileDownloadButton = document.getElementById("fileDownloadButton") as HTMLButtonElement;
export var CtrlAltDelButton = document.getElementById("ctrlAltDelButton") as HTMLButtonElement;
export var TouchKeyboardInput = document.getElementById("touchKeyboardInput") as HTMLTextAreaElement;
export var ClipboardTransferMenu = document.getElementById("clipboardTransferMenu") as HTMLDivElement;
export var ClipboardTransferButton = document.getElementById("clipboardTransferButton") as HTMLButtonElement;
export var TypeClipboardButton = document.getElementById("typeClipboardButton") as HTMLButtonElement;
export var ConnectionP2PIcon = document.getElementById("connectionP2PIcon") as HTMLElement;
export var ConnectionRelayedIcon = document.getElementById("connectionRelayedIcon") as HTMLElement;
export var WindowsSessionSelect = document.getElementById("windowsSessionSelect") as HTMLSelectElement;
export var ViewOnlyButton = document.getElementById("viewOnlyButton") as HTMLButtonElement;
export var FullScreenButton = document.getElementById("fullScreenButton") as HTMLButtonElement;
export var ToastsWrapper = document.getElementById("toastsWrapper") as HTMLDivElement;
export var MbpsDiv = document.getElementById("mbpsDiv") as HTMLDivElement;
export var FpsDiv = document.getElementById("fpsDiv") as HTMLDivElement;
export var LatencyDiv = document.getElementById("latencyDiv") as HTMLDivElement;
export var GpuDiv = document.getElementById("gpuAcceleratedDiv") as HTMLDivElement;
export var WorkAreaGrid = document.getElementById("workAreaGrid") as HTMLDivElement;
export var BackgroundLayers = document.getElementById("backgroundLayers") as HTMLDivElement;
export var ExtrasMenu = document.getElementById("extrasMenu") as HTMLDivElement;
export var ExtrasMenuButton = document.getElementById("extrasMenuButton") as HTMLButtonElement;
export var WindowsSessionMenu = document.getElementById("windowsSessionMenu") as HTMLDivElement;
export var WindowsSessionMenuButton = document.getElementById("windowsSessionMenuButton") as HTMLButtonElement;
export var MetricsButton = document.getElementById("metricsButton") as HTMLButtonElement;
export var MetricsFrame = document.getElementById("metricsFrame") as HTMLDivElement;
export var BetaPillPullDown = document.getElementById("betaPillPullDown") as HTMLDivElement;

export var ViewerRightSidebar = document.getElementById("viewerRightSidebar") as HTMLElement;
export var SidebarToggleBtn = document.getElementById("sidebarToggleBtn") as HTMLButtonElement;
export var SidebarCloseBtn = document.getElementById("sidebarCloseBtn") as HTMLButtonElement;

export var CmdPromptButton = document.getElementById("cmdPromptButton") as HTMLButtonElement;
export var CmdPromptButtonText = document.getElementById("cmdPromptButtonText") as HTMLSpanElement;
export var CompMgmtButton = document.getElementById("compMgmtButton") as HTMLButtonElement;
export var TaskManagerButton = document.getElementById("taskManagerButton") as HTMLButtonElement;
export var TaskManagerButtonText = document.getElementById("taskManagerButtonText") as HTMLSpanElement;
export var ServicesButton = document.getElementById("servicesButton") as HTMLButtonElement;
export var RebootDeviceButton = document.getElementById("rebootDeviceButton") as HTMLButtonElement;
export var RebootConfirmModal = document.getElementById("rebootConfirmModal") as HTMLDivElement;
export var CancelRebootButton = document.getElementById("cancelRebootButton") as HTMLButtonElement;
export var ConfirmRebootButton = document.getElementById("confirmRebootButton") as HTMLButtonElement;

export var ColorResolutionButton = document.getElementById("colorResolutionButton") as HTMLButtonElement;
export var ColorResolutionMenu = document.getElementById("colorResolutionMenu") as HTMLDivElement;
export var ColorResolutionLabel = document.getElementById("colorResolutionLabel") as HTMLSpanElement;

export var ScreenScaleButton = document.getElementById("screenScaleButton") as HTMLButtonElement;
export var ScreenScaleMenu = document.getElementById("screenScaleMenu") as HTMLDivElement;
export var ScreenScaleLabel = document.getElementById("screenScaleLabel") as HTMLSpanElement;

export var DiagDropdownBtn = document.getElementById("diagDropdownBtn") as HTMLButtonElement;
export var DiagMoreMenu = document.getElementById("diagMoreMenu") as HTMLDivElement;

export var DisplayDropdownBtn = document.getElementById("displayDropdownBtn") as HTMLButtonElement;
export var DisplayMoreMenu = document.getElementById("displayMoreMenu") as HTMLDivElement;

export var InputDropdownBtn = document.getElementById("inputDropdownBtn") as HTMLButtonElement;
export var InputMoreMenu = document.getElementById("inputMoreMenu") as HTMLDivElement;

export var NativeScreenWidth = 0;
export var NativeScreenHeight = 0;

export function CloseAllPopupMenus(exceptMenuId: string | null) {
    document.querySelectorAll(".popup-menu").forEach(x => {
        if (x.id != exceptMenuId) {
            const el = x as HTMLElement;
            // Don't close permanently-open inline panels (e.g. Diagnostics & Admin panel)
            if (!el.classList.contains("inline-panel")) {
                el.classList.remove("open");
            }
            if (!el.classList.contains("tool-submenu-panel")) {
                el.style.left = "";
                el.style.top = "";
                el.style.right = "";
            }
        }
    });
    document.querySelectorAll(".category-dropdown-btn").forEach(btn => {
        btn.classList.remove("active");
    });
    const parentMap: [HTMLButtonElement | null, string][] = [
        [ChangeScreenButton, "screenSelectMenu"],
        [WindowsSessionMenuButton, "windowsSessionMenu"],
        [ScreenScaleButton, "screenScaleMenu"],
        [ColorResolutionButton, "colorResolutionMenu"],
        [FileTransferButton, "fileTransferMenu"],
        [document.getElementById("captureEngineButton") as HTMLButtonElement | null, "captureEngineMenu"],
        [document.getElementById("videoCodecButton") as HTMLButtonElement | null, "videoCodecMenu"],
    ];
    parentMap.forEach(([btn, id]) => {
        if (btn && exceptMenuId !== id) {
            btn.classList.remove("active");
        }
    });
}

const ALLOWED_CSS_CURSORS = new Set<string>([
    "default",
    "auto",
    "none",
    "pointer",
    "progress",
    "wait",
    "crosshair",
    "text",
    "move",
    "not-allowed",
    "grab",
    "grabbing",
    "ew-resize",
    "ns-resize",
    "nesw-resize",
    "nwse-resize",
    "col-resize",
    "row-resize",
]);

export function sanitizeCursorCss(cssOverride: string | null | undefined): string {
    const normalized = String(cssOverride ?? "").trim().toLowerCase();
    return ALLOWED_CSS_CURSORS.has(normalized) ? normalized : "default";
}

let confirmDialogCounter = 0;

export function ConfirmModal(
    title: string,
    message: string,
    confirmLabel: string = "Download"
): Promise<boolean> {
    return new Promise((resolve) => {
        const dialog = document.createElement("dialog");
        dialog.classList.add("viewer-confirm-dialog");
        const titleId = `viewer-confirm-title-${++confirmDialogCounter}`;
        dialog.setAttribute("aria-labelledby", titleId);

        const heading = document.createElement("h1");
        heading.id = titleId;
        heading.className = "viewer-confirm-title";
        heading.textContent = title;

        const body = document.createElement("p");
        body.className = "viewer-confirm-body";
        body.textContent = message;

        const form = document.createElement("form");
        form.method = "dialog";
        form.className = "buttons-footer";

        const cancelBtn = document.createElement("button");
        cancelBtn.type = "submit";
        cancelBtn.value = "cancel";
        cancelBtn.autofocus = true;
        cancelBtn.textContent = "Cancel";

        const confirmBtn = document.createElement("button");
        confirmBtn.type = "submit";
        confirmBtn.value = "confirm";
        confirmBtn.className = "viewer-confirm-primary";
        confirmBtn.textContent = confirmLabel;

        form.appendChild(cancelBtn);
        form.appendChild(confirmBtn);
        dialog.appendChild(heading);
        dialog.appendChild(body);
        dialog.appendChild(form);

        dialog.addEventListener("close", () => {
            const accepted = dialog.returnValue === "confirm";
            dialog.returnValue = "";
            dialog.remove();
            resolve(accepted);
        });

        document.body.appendChild(dialog);
        if (typeof dialog.showModal === "function") {
            dialog.showModal();
        } else {
            dialog.setAttribute("open", "");
        }
    });
}

export function Prompt(promptMessage: string): Promise<string> {
    return new Promise((resolve) => {
        const modalDiv = document.createElement("div");
        modalDiv.classList.add("modal-prompt");

        const messageDiv = document.createElement("div");
        messageDiv.textContent = promptMessage;

        const responseInput = document.createElement("input");

        const buttonsDiv = document.createElement("div");
        buttonsDiv.classList.add("buttons-footer");

        const cancelButton = document.createElement("button");
        cancelButton.type = "button";
        cancelButton.textContent = "Cancel";

        const okButton = document.createElement("button");
        okButton.type = "button";
        okButton.textContent = "OK";

        buttonsDiv.appendChild(okButton);
        buttonsDiv.appendChild(cancelButton);
        modalDiv.appendChild(messageDiv);
        modalDiv.appendChild(responseInput);
        modalDiv.appendChild(buttonsDiv);

        document.body.appendChild(modalDiv);

        okButton.onclick = () => {
            modalDiv.remove();
            resolve(responseInput.value);
        };

        cancelButton.onclick = () => {
            modalDiv.remove();
            resolve(null);
        };
    });
}


export function UpdateScreenViewerSize() {
    if (!ScreenViewer || !ScreenViewerWrapper) return;

    if (ScreenViewer.classList.contains("stretch")) {
        ScreenViewer.style.width = "100%";
        ScreenViewer.style.height = "100%";
        ScreenViewer.style.maxWidth = "100%";
        ScreenViewer.style.maxHeight = "100%";
        return;
    }

    if (ScreenViewer.classList.contains("fit")) {
        const wrapperW = ScreenViewerWrapper.clientWidth;
        const wrapperH = ScreenViewerWrapper.clientHeight;
        if (wrapperW <= 0 || wrapperH <= 0) return;

        const nativeW = NativeScreenWidth > 0 ? NativeScreenWidth : (ScreenViewer.width > 0 ? ScreenViewer.width : 1920);
        const nativeH = NativeScreenHeight > 0 ? NativeScreenHeight : (ScreenViewer.height > 0 ? ScreenViewer.height : 1080);
        const screenAspect = nativeW / nativeH;
        const wrapperAspect = wrapperW / wrapperH;

        let targetW: number;
        let targetH: number;

        if (wrapperAspect > screenAspect) {
            // Wrapper is wider than remote aspect ratio -> height constrained
            targetH = wrapperH;
            targetW = Math.round(targetH * screenAspect);
        } else {
            // Wrapper is taller than remote aspect ratio -> width constrained
            targetW = wrapperW;
            targetH = Math.round(targetW / screenAspect);
        }

        ScreenViewer.style.width = `${targetW}px`;
        ScreenViewer.style.height = `${targetH}px`;
        ScreenViewer.style.maxWidth = "100%";
        ScreenViewer.style.maxHeight = "100%";
    }
}

export function SetScreenSize(width: number, height: number) {
    NativeScreenWidth = width;
    NativeScreenHeight = height;
    ScreenViewer.width = width;
    ScreenViewer.height = height;
    if (Screen2DContext) {
        Screen2DContext.clearRect(0, 0, width, height);
    }
    UpdateScreenViewerSize();
}

export function SetStatusMessage(message: string) {
    StatusMessage.innerText = message;
}

export function ShowToast(message: string) {
    const messageDiv = document.createElement("div");
    messageDiv.classList.add("toast-message");
    messageDiv.textContent = message;
    ToastsWrapper.appendChild(messageDiv);
    window.setTimeout(() => {
        messageDiv.remove();
    }, 5000);
}


export function ToggleConnectUI(shown: boolean) {
    if (shown) {
        ConnectButton.innerText = "Connect";
        Screen2DContext.clearRect(0, 0, ScreenViewer.width, ScreenViewer.height);
        ScreenViewerWrapper.setAttribute("hidden", "hidden");
        if (ViewerApp.Mode == RemoteControlMode.Attended) {
            ConnectBox.style.removeProperty("display");
            ConnectHeader.style.removeProperty("display");
        }
        BlockInputButton.classList.remove("toggled");
        AudioButton.classList.remove("toggled");
        WorkAreaGrid.style.display = "none";
        BackgroundLayers.classList.remove("d-none");
        CloseAllPopupMenus(null);
    }
    else {
        ConnectBox.style.display = "none";
        ConnectHeader.style.display = "none";
        ScreenViewerWrapper.removeAttribute("hidden");
        StatusMessage.textContent = "";
        WorkAreaGrid.style.removeProperty("display");
        BackgroundLayers.classList.add("d-none");
    }

    ConnectButton.disabled = !ViewerApp.RequesterName || !ViewerApp.SessionId;
}

export function UpdateCursor(imageBytes: Uint8Array, hotSpotX: number, hotSpotY: number, cssOverride: string) {
    if (cssOverride) {
        ScreenViewer.style.cursor = sanitizeCursorCss(cssOverride);
    }
    else if (imageBytes.byteLength == 0) {
        ScreenViewer.style.cursor = "default";
    }
    else {
        const base64 = ConvertUInt8ArrayToBase64(imageBytes);
        const safeX = Number.isFinite(hotSpotX) ? hotSpotX : 0;
        const safeY = Number.isFinite(hotSpotY) ? hotSpotY : 0;
        ScreenViewer.style.cursor = `url('data:image/png;base64,${base64}') ${safeX} ${safeY}, default`;
    }
}

export function UpdateDisplays(selectedDisplay: string, displayNames: string[]) {
    ScreenSelectMenu.textContent = "";
    if (displayNames.length > 1) {
        const header = document.createElement("div");
        header.className = "submenu-header";
        header.innerText = "Select Active Monitor";
        ScreenSelectMenu.appendChild(header);
    }
    for (let i = 0; i < displayNames.length; i++) {
        const button = document.createElement("button");
        button.className = "tool-submenu-btn";
        const isSelected = displayNames[i] == selectedDisplay || (selectedDisplay == "" && i == 0);
        const iconEl = document.createElement("i");
        iconEl.className = `fas fa-desktop ${isSelected ? "icon-cyan" : "icon-blue"}`;
        const labelSpan = document.createElement("span");
        labelSpan.textContent = `Monitor ${i} ${isSelected ? "(Primary)" : ""}`.trim();
        button.appendChild(iconEl);
        button.appendChild(document.createTextNode(" "));
        button.appendChild(labelSpan);
        if (isSelected) {
            button.classList.add("toggled");
        }
        ScreenSelectMenu.appendChild(button);
        button.onclick = (ev: MouseEvent) => {
            ViewerApp.MessageSender.SendSelectScreen(displayNames[i]);
            ScreenSelectMenu.classList.remove("open");
            if (ChangeScreenButton) ChangeScreenButton.classList.remove("active");
            ScreenSelectMenu.querySelectorAll("button").forEach(b => {
                b.classList.remove("toggled");
                const icon = b.querySelector("i");
                if (icon) icon.className = "fas fa-desktop icon-blue";
            });
            button.classList.add("toggled");
            const activeIcon = button.querySelector("i");
            if (activeIcon) activeIcon.className = "fas fa-desktop icon-cyan";
            ShowToast(`Switched to Monitor ${i}`);
        };
    }
}


export function UpdateMetrics(metricsDto: SessionMetricsDto) {
    FpsDiv.textContent = metricsDto.Fps.toFixed(0);
    MbpsDiv.textContent = metricsDto.Mbps.toFixed(2);
    LatencyDiv.textContent = `${metricsDto.RoundTripLatency.toFixed(2)}ms`;
    GpuDiv.textContent = metricsDto.IsGpuAccelerated ? "Enabled" : "Unavailable";
    const engine = metricsDto.CaptureEngine || (metricsDto.IsGpuAccelerated ? "GPU" : "Software");
    const engineDiv = document.getElementById("captureEngineDiv");
    if (engineDiv) {
        engineDiv.textContent = engine;
    }
    const autoText = document.getElementById("captureEngineAutoText");
    if (autoText && engine) {
        autoText.textContent = `Auto (${engine})`;
    }
    const engineLabel = document.getElementById("captureEngineLabel");
    if (engineLabel && engine) {
        engineLabel.textContent = engine;
        engineLabel.title = engine;
    }
    const codec = metricsDto.VideoCodec || (metricsDto.IsGpuAccelerated ? "H.264" : "JPEG");
    const codecDiv = document.getElementById("videoCodecDiv");
    if (codecDiv) {
        codecDiv.textContent = codec;
    }
    const codecAutoText = document.getElementById("videoCodecAutoText");
    if (codecAutoText && codec) {
        codecAutoText.textContent = `Auto (${codec})`;
    }
    const codecLabel = document.getElementById("videoCodecLabel");
    if (codecLabel && codec) {
        const shortCodec = codec.split("·")[0].trim();
        codecLabel.textContent = shortCodec;
        codecLabel.title = codec;
    }
}

export function UpdateWindowsSessions(windowsSessions: Array<WindowsSession>) {
    while (WindowsSessionSelect.options.length > 0) {
        WindowsSessionSelect.options.remove(0);
    }

    WindowsSessionSelect.options.add(document.createElement("option"));

    windowsSessions.forEach(x => {
        let sessionType;

        if (typeof x.Type == "number") {
            sessionType = x.Type == WindowsSessionType.Console ? "Console" : "RDP";
        }
        else {
            sessionType = x.Type;
        }

        const option = document.createElement("option");
        option.value = String(x.ID);
        option.text = `${sessionType} (ID: ${x.ID} | User: ${x.Username})`;
        option.title = `${sessionType} Session (ID: ${x.ID} | User: ${x.Username})`;
        WindowsSessionSelect.options.add(option);
    });
}

export function SetColorResolution(percent: number) {
    if (!ScreenViewer) return;
    if (percent <= 0) {
        ScreenViewer.style.filter = "grayscale(100%) saturate(0%)";
        if (ColorResolutionLabel) ColorResolutionLabel.innerText = "0% (B&W)";
    } else if (percent >= 100) {
        ScreenViewer.style.filter = "none";
        if (ColorResolutionLabel) ColorResolutionLabel.innerText = "100%";
    } else {
        ScreenViewer.style.filter = `saturate(${percent}%)`;
        if (ColorResolutionLabel) ColorResolutionLabel.innerText = `${percent}%`;
    }

    document.querySelectorAll(".color-res-option").forEach(btn => {
        const resVal = btn.getAttribute("data-res");
        if (resVal && Number(resVal) === percent) {
            btn.classList.add("toggled");
        } else {
            btn.classList.remove("toggled");
        }
    });
}

export function SetScreenScale(scale: string) {
    if (!ScreenViewer) return;
    if (scale === "fit") {
        ScreenViewer.classList.add("fit");
        ScreenViewer.classList.remove("stretch");
        if (FitToScreenButton) FitToScreenButton.classList.add("toggled");
        if (ScreenScaleLabel) ScreenScaleLabel.innerText = "Fit";
        UpdateScreenViewerSize();
    } else if (scale === "stretch") {
        ScreenViewer.classList.remove("fit");
        ScreenViewer.classList.add("stretch");
        if (FitToScreenButton) FitToScreenButton.classList.remove("toggled");
        if (ScreenScaleLabel) ScreenScaleLabel.innerText = "Stretch";
        UpdateScreenViewerSize();
    } else {
        const factor = Number(scale) / 100;
        ScreenViewer.classList.remove("fit");
        ScreenViewer.classList.remove("stretch");
        if (FitToScreenButton) FitToScreenButton.classList.remove("toggled");

        const nativeW = NativeScreenWidth > 0 ? NativeScreenWidth : (ScreenViewer.width > 0 ? ScreenViewer.width : 1920);
        const nativeH = NativeScreenHeight > 0 ? NativeScreenHeight : (ScreenViewer.height > 0 ? ScreenViewer.height : 1080);
        ScreenViewer.style.width = `${Math.round(nativeW * factor)}px`;
        ScreenViewer.style.height = `${Math.round(nativeH * factor)}px`;
        ScreenViewer.style.maxWidth = "none";
        ScreenViewer.style.maxHeight = "none";
        if (ScreenScaleLabel) ScreenScaleLabel.innerText = `${scale}%`;
    }

    document.querySelectorAll(".screen-scale-option").forEach(btn => {
        const scaleVal = btn.getAttribute("data-scale");
        if (scaleVal === scale) {
            btn.classList.add("toggled");
        } else {
            btn.classList.remove("toggled");
        }
    });
}

export function ApplyPlatformAdjustments(platform: string) {
    const plat = (platform || "").toLowerCase();
    const isMac = plat.includes("mac") || plat.includes("darwin") || plat.includes("osx") || plat.includes("apple");
    const isLinux = plat.includes("linux") || plat.includes("ubuntu") || plat.includes("debian") || plat.includes("centos") || plat.includes("rhel") || plat.includes("arch");
    const targetOs = isMac ? "macos" : isLinux ? "linux" : "windows";

    document.querySelectorAll<HTMLElement>("[data-os]").forEach(el => {
        const osAttr = (el.getAttribute("data-os") || "all").toLowerCase();
        const osList = osAttr.split(/[,\s]+/).filter(Boolean);
        const visible = osList.includes("all") || osList.includes(targetOs);
        el.setAttribute("data-os-hidden", visible ? "false" : "true");
        el.classList.toggle("d-none", !visible);
    });

    if (isMac) {
        const captureEngineButton = document.getElementById("captureEngineButton");
        const captureEngineMenu = document.getElementById("captureEngineMenu");
        if (captureEngineButton && captureEngineMenu && !captureEngineButton.dataset.wired) {
            captureEngineButton.dataset.wired = "true";
            captureEngineButton.addEventListener("click", (ev) => {
                ev.stopPropagation();
                const isOpen = captureEngineMenu.classList.contains("open");
                CloseAllPopupMenus(captureEngineMenu.id);
                if (!isOpen) {
                    captureEngineMenu.classList.add("open");
                    captureEngineButton.classList.add("active");
                } else {
                    captureEngineMenu.classList.remove("open");
                    captureEngineButton.classList.remove("active");
                }
            });

            document.querySelectorAll<HTMLElement>(".capture-engine-option").forEach(btn => {
                btn.addEventListener("click", () => {
                    const engine = btn.getAttribute("data-engine") || "auto";
                    document.querySelectorAll(".capture-engine-option").forEach(b => b.classList.remove("toggled"));
                    btn.classList.add("toggled");
                    captureEngineMenu.classList.remove("open");
                    captureEngineButton.classList.remove("active");

                    const engineDiv = document.getElementById("captureEngineDiv");
                    if (engineDiv) {
                        engineDiv.textContent = engine === "coregraphics"
                            ? "CoreGraphics (switching...)"
                            : engine === "screencapturekit"
                                ? "ScreenCaptureKit (switching...)"
                                : "Auto (switching...)";
                    }
                    const engineLabel = document.getElementById("captureEngineLabel");
                    if (engineLabel) {
                        engineLabel.textContent = engine === "coregraphics"
                            ? "CoreGraphics"
                            : engine === "screencapturekit"
                                ? "ScreenCaptureKit"
                                : "Auto";
                    }
                    void ViewerApp.ViewerHubConnection?.SetCaptureEngine(engine);
                    const label = btn.textContent?.trim() || engine;
                    ShowToast(`Switching capture engine to ${label}...`);
                });
            });
        }
        const videoCodecButton = document.getElementById("videoCodecButton");
        const videoCodecMenu = document.getElementById("videoCodecMenu");
        if (videoCodecButton && videoCodecMenu && !videoCodecButton.dataset.wired) {
            videoCodecButton.dataset.wired = "true";
            videoCodecButton.addEventListener("click", (ev) => {
                ev.stopPropagation();
                const isOpen = videoCodecMenu.classList.contains("open");
                CloseAllPopupMenus(videoCodecMenu.id);
                if (!isOpen) {
                    videoCodecMenu.classList.add("open");
                    videoCodecButton.classList.add("active");
                } else {
                    videoCodecMenu.classList.remove("open");
                    videoCodecButton.classList.remove("active");
                }
            });

            document.querySelectorAll<HTMLElement>(".video-codec-option").forEach(btn => {
                btn.addEventListener("click", () => {
                    const codec = btn.getAttribute("data-codec") || "auto";
                    document.querySelectorAll(".video-codec-option").forEach(b => b.classList.remove("toggled"));
                    btn.classList.add("toggled");
                    videoCodecMenu.classList.remove("open");
                    videoCodecButton.classList.remove("active");

                    const codecDiv = document.getElementById("videoCodecDiv");
                    if (codecDiv) {
                        codecDiv.textContent = codec === "jpeg"
                            ? "JPEG · SignalR (switching...)"
                            : codec === "h264"
                                ? "H.264 · VideoToolbox (switching...)"
                                : "Auto (switching...)";
                    }
                    const codecLabel = document.getElementById("videoCodecLabel");
                    if (codecLabel) {
                        codecLabel.textContent = codec === "jpeg"
                            ? "JPEG"
                            : codec === "h264"
                                ? "H.264"
                                : "Auto";
                    }
                    void ViewerApp.ViewerHubConnection?.SetVideoCodec(codec);
                    const label = btn.textContent?.trim() || codec;
                    ShowToast(`Switching video codec to ${label}...`);
                });
            });
        }
        if (CmdPromptButtonText) CmdPromptButtonText.innerText = "Terminal";
        if (CmdPromptButton) {
            CmdPromptButton.title = "Open Terminal.app on remote Mac desktop";
            CmdPromptButton.classList.remove("d-none");
        }
        if (CompMgmtButton) CompMgmtButton.classList.add("d-none");
        if (ServicesButton) ServicesButton.classList.add("d-none");
        if (TaskManagerButtonText) TaskManagerButtonText.innerText = "Activity Monitor";
        if (TaskManagerButton) {
            TaskManagerButton.title = "Open Activity Monitor on remote Mac desktop";
            TaskManagerButton.classList.remove("d-none");
        }
        if (CtrlAltDelButton) CtrlAltDelButton.classList.add("d-none");
    } else if (isLinux) {
        if (CmdPromptButtonText) CmdPromptButtonText.innerText = "Terminal";
        if (CmdPromptButton) {
            CmdPromptButton.title = "Open terminal emulator on remote Linux desktop";
            CmdPromptButton.classList.remove("d-none");
        }
        if (CompMgmtButton) CompMgmtButton.classList.add("d-none");
        if (ServicesButton) ServicesButton.classList.add("d-none");
        if (TaskManagerButtonText) TaskManagerButtonText.innerText = "System Monitor";
        if (TaskManagerButton) {
            TaskManagerButton.title = "Open System Monitor on remote Linux desktop";
            TaskManagerButton.classList.remove("d-none");
        }
        if (CtrlAltDelButton) CtrlAltDelButton.classList.add("d-none");
    } else {
        // Windows default
        if (CmdPromptButtonText) CmdPromptButtonText.innerText = "Command Prompt";
        if (CmdPromptButton) {
            CmdPromptButton.title = "Open elevated Command Prompt on remote Windows session";
            CmdPromptButton.classList.remove("d-none");
        }
        if (CompMgmtButton) {
            CompMgmtButton.title = "Open elevated Computer Management on remote Windows desktop";
            CompMgmtButton.classList.remove("d-none");
        }
        if (TaskManagerButtonText) TaskManagerButtonText.innerText = "Task Manager";
        if (TaskManagerButton) {
            TaskManagerButton.title = "Open elevated Task Manager on remote Windows desktop";
            TaskManagerButton.classList.remove("d-none");
        }
        if (ServicesButton) {
            ServicesButton.title = "Open elevated Services MMC on remote Windows desktop";
            ServicesButton.classList.remove("d-none");
        }
        if (CtrlAltDelButton) CtrlAltDelButton.classList.remove("d-none");
    }
}


