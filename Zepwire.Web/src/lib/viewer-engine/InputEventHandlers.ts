/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable no-var */


import {
    AudioButton,
    ChangeScreenButton,
    PopupMenus,
    ScreenSelectMenu,
    ClipboardTransferButton,
    ClipboardTransferMenu,
    TypeClipboardButton,
    ConnectButton,
    CtrlAltDelButton,
    DisconnectButton,
    FileTransferButton,
    FileTransferInput,
    FitToScreenButton,
    ScreenViewer,
    BlockInputButton,
    InviteButton,
    KeyboardButton,
    TouchKeyboardInput,
    MenuFrame,
    MenuButton,
    ScreenViewerWrapper,
    WindowsSessionSelect,
    FileTransferMenu,
    FileUploadButtton,
    FileDownloadButton,
    ViewOnlyButton,
    FullScreenButton,
    RequesterNameInput,
    SessionIDInput,
    ConnectForm,
    CloseAllPopupMenus,
    ExtrasMenu,
    ExtrasMenuButton,
    WindowsSessionMenuButton,
    WindowsSessionMenu,
    MetricsButton,
    MetricsFrame,
    SetStatusMessage,
    BetaPillPullDown,
    CmdPromptButton,
    CompMgmtButton,
    TaskManagerButton,
    ServicesButton,
    RebootDeviceButton,
    RebootConfirmModal,
    CancelRebootButton,
    ConfirmRebootButton,
    ColorResolutionButton,
    ColorResolutionMenu,
    ScreenScaleButton,
    ScreenScaleMenu,
    ScreenScaleLabel,
    SetColorResolution,
    SetScreenScale,
    UpdateScreenViewerSize,
    ViewerRightSidebar,
    SidebarToggleBtn,
    SidebarCloseBtn,
    DiagDropdownBtn,
    DiagMoreMenu,
    DisplayDropdownBtn,
    DisplayMoreMenu,
    InputDropdownBtn,
    InputMoreMenu,
    WorkAreaGrid,
} from "./UI";
import { Sound } from "./Sound";
import { ViewerApp } from "./App";
import { Point } from "./Models/Point";
import { UploadFiles } from "./FileTransferService";
import { RemoteControlMode } from "./Enums/RemoteControlMode";
import { HubConnectionState } from "./Enums/HubConnectionState";
import { GetDistanceBetween } from "./Utilities";
import { ShowToast } from "./UI";

let isDragging: boolean;
let currentPointerDevice: string;
let currentTouchCount: number;
let isPinchZooming: boolean;
let startPinchPoint1: Point;
let startPinchPoint2: Point;
let lastPinchDistance: number;
let longPressStarted: boolean;
let longPressStartOffsetX: number;
let longPressStartOffsetY: number;
let lastPinchCenterX: number;
let lastPinchCenterY: number;
let isScrolling: boolean;
let lastScrollTime: number;
let lastScrollTouchY1: number;
let lastScrollTouchY2: number;
let lastPointerMove = Date.now();
let pointerMoveTimeout = -1;

export function ApplyInputHandlers() {
    AudioButton.addEventListener("click", async (ev) => {
        AudioButton.classList.toggle("toggled");
        const toggleOn = AudioButton.classList.contains("toggled");
        const audioLabel = document.getElementById("audioStreamLabel");
        if (audioLabel) {
            if (toggleOn) {
                audioLabel.classList.remove("d-none");
            } else {
                audioLabel.classList.add("d-none");
            }
        }
        ShowToast(toggleOn ? "Streaming remote audio..." : "Audio stream muted.");
        if (toggleOn) {
            Sound.Init();
        }
        await ViewerApp.MessageSender.SendToggleAudio(toggleOn);
    });
    ChangeScreenButton.addEventListener("click", (ev) => {
        ev.stopPropagation();
        const isOpen = ScreenSelectMenu.classList.contains("open");
        CloseAllPopupMenus(ScreenSelectMenu.id);

        if (!isOpen) {
            if (ScreenSelectMenu.children.length === 0) {
                ScreenSelectMenu.innerHTML = `<div class="submenu-header">Select Active Monitor</div><button class="tool-submenu-btn toggled"><i class="fas fa-desktop icon-cyan"></i> <span>Monitor 0 (Primary)</span></button>`;
            }
            ScreenSelectMenu.classList.add("open");
            ChangeScreenButton.classList.add("active");
        } else {
            ScreenSelectMenu.classList.remove("open");
            ChangeScreenButton.classList.remove("active");
        }
    });

    ClipboardTransferButton.addEventListener("click", async (ev) => {
        ev.stopPropagation();
        if (ViewerApp.ViewOnlyMode) {
            ShowToast("View-only mode is enabled.");
            return;
        }

        if (!navigator.clipboard?.readText) {
            CloseAllPopupMenus(ClipboardTransferMenu.id);
            const rect = ClipboardTransferButton.getBoundingClientRect();
            ClipboardTransferMenu.style.left = `${rect.left.toFixed(0)}px`;
            ClipboardTransferMenu.style.top = `${(rect.bottom + 4).toFixed(0)}px`;
            ClipboardTransferMenu.classList.toggle("open");
            return;
        }

        try {
            const text = await navigator.clipboard.readText();
            if (!text) {
                ShowToast("Clipboard is empty.");
                return;
            }
            await ViewerApp.MessageSender.SendTextTransfer(text, true);
            ShowToast("Clipboard sent to remote computer!");
        } catch (err) {
            console.warn("Direct clipboard read error, falling back to menu:", err);
            CloseAllPopupMenus(ClipboardTransferMenu.id);
            const rect = ClipboardTransferButton.getBoundingClientRect();
            ClipboardTransferMenu.style.left = `${rect.left.toFixed(0)}px`;
            ClipboardTransferMenu.style.top = `${(rect.bottom + 4).toFixed(0)}px`;
            ClipboardTransferMenu.classList.toggle("open");
        }
    });
    ViewOnlyButton.addEventListener("click", () => {
        ViewOnlyButton.classList.toggle("toggled");
        ViewerApp.ViewOnlyMode = ViewOnlyButton.classList.contains("toggled");
    });
    TypeClipboardButton.addEventListener("click", (ev) => {
        if (
            location.protocol !== "https:" &&
            location.hostname !== "localhost" &&
            location.hostname !== "127.0.0.1"
        ) {
            alert(
                "Clipboard API only works in a secure context (i.e. HTTPS or localhost)."
            );
            return;
        }

        if (!navigator.clipboard?.readText) {
            alert("Clipboard access isn't supported on this browser.");
            return;
        }

        if (ViewerApp.ViewOnlyMode) {
            alert("View-only mode is enabled.");
            return;
        }

        navigator.clipboard.readText().then(
            async (text) => {
                await ViewerApp.MessageSender.SendTextTransfer(text, true);
                ShowToast("Clipboard sent!");
            },
            (reason) => {
                alert("Unable to read clipboard.  Please check your permissions.");
                console.log("Unable to read clipboard.  Reason: " + reason);
            }
        );
    });
    ConnectButton.addEventListener("click", () => {
        if (!ConnectForm.checkValidity()) {
            return;
        }
        ViewerApp.ConnectToClient();
    });
    CtrlAltDelButton.addEventListener("click", async () => {
        if (ViewerApp.ViewOnlyMode) {
            ShowToast("View-only mode is enabled.");
            return;
        }

        CloseAllPopupMenus(null);
        await ViewerApp.MessageSender.SendCtrlAltDel();
    });
    DisconnectButton.addEventListener("click", (ev) => {
        ConnectButton.removeAttribute("disabled");
        ConnectButton.innerText = "Connect";
        SetStatusMessage("Connection closed.");
        ViewerApp.ViewerHubConnection.Connection.stop();
        if (location.search.includes("fromApi=true")) {
            window.close();
        }
    });

    [SessionIDInput, RequesterNameInput].forEach((x) => {
        x.addEventListener("keypress", (ev: KeyboardEvent) => {
            if (!SessionIDInput.value || !RequesterNameInput.value) {
                return;
            }

            if (ev.key.toLowerCase() == "enter") {
                ViewerApp.ConnectToClient();
            }
        });

        x.addEventListener("input", () => {
            if (!SessionIDInput.value || !RequesterNameInput.value) {
                ConnectButton.setAttribute("disabled", "disabled");
            } else {
                ConnectButton.removeAttribute("disabled");
            }
        });
    });
    ExtrasMenuButton.addEventListener("click", (ev) => {
        ev.stopPropagation();

        CloseAllPopupMenus(ExtrasMenu.id);

        const x =
            document.body.clientWidth -
            ExtrasMenuButton.getBoundingClientRect().right;
        const right = `${x.toFixed(0)}px`;
        const y = ExtrasMenuButton.getBoundingClientRect().bottom;
        const top = `${y.toFixed(0)}px`;

        ExtrasMenu.style.right = right;
        ExtrasMenu.style.top = top;
        ExtrasMenu.classList.toggle("open");

        window.addEventListener(
            "click",
            () => {
                CloseAllPopupMenus(null);
            },
            { once: true }
        );
    });
    FileTransferButton.addEventListener("click", (ev) => {
        ev.stopPropagation();
        const isOpen = FileTransferMenu.classList.contains("open");
        CloseAllPopupMenus(FileTransferMenu.id);

        if (!isOpen) {
            FileTransferMenu.classList.add("open");
            FileTransferButton.classList.add("active");
        } else {
            FileTransferMenu.classList.remove("open");
            FileTransferButton.classList.remove("active");
        }
    });
    FileUploadButtton.addEventListener("click", (ev) => {
        ev.stopPropagation();
        if (ViewerApp.ViewOnlyMode) {
            ShowToast("View-only mode is enabled.");
            return;
        }
        FileTransferInput.click();
    });
    FileDownloadButton.addEventListener("click", async (ev) => {
        ev.stopPropagation();
        if (ViewerApp.ViewOnlyMode) {
            ShowToast("View-only mode is enabled.");
            return;
        }
        ShowToast("Opening remote file manager...");
        await ViewerApp.MessageSender.SendOpenFileTransferWindow();
    });
    FileTransferInput.addEventListener("change", (ev) => {
        if (FileTransferInput.files && FileTransferInput.files.length > 0) {
            ShowToast(`Uploading ${FileTransferInput.files.length} file(s)...`);
            UploadFiles(FileTransferInput.files);
        }
    });
    FitToScreenButton.addEventListener("click", () => {
        FitToScreenButton.classList.toggle("toggled");
        if (FitToScreenButton.classList.contains("toggled")) {
            SetScreenScale("fit");
        } else {
            SetScreenScale("100");
        }
    });

    if (ScreenScaleButton && ScreenScaleMenu) {
        ScreenScaleButton.addEventListener("click", (ev) => {
            ev.stopPropagation();
            const isOpen = ScreenScaleMenu.classList.contains("open");
            CloseAllPopupMenus(ScreenScaleMenu.id);
            if (!isOpen) {
                ScreenScaleMenu.classList.add("open");
                ScreenScaleButton.classList.add("active");
            } else {
                ScreenScaleMenu.classList.remove("open");
                ScreenScaleButton.classList.remove("active");
            }
        });

        document.querySelectorAll(".screen-scale-option").forEach(btn => {
            btn.addEventListener("click", (ev) => {
                const scale = (ev.currentTarget as HTMLElement).getAttribute("data-scale") || "fit";
                SetScreenScale(scale);
                document.querySelectorAll(".screen-scale-option").forEach(b => b.classList.remove("toggled"));
                (ev.currentTarget as HTMLElement).classList.add("toggled");
                ScreenScaleMenu.classList.remove("open");
                ScreenScaleButton.classList.remove("active");
            });
        });
    }

    if (ColorResolutionButton && ColorResolutionMenu) {
        ColorResolutionButton.addEventListener("click", (ev) => {
            ev.stopPropagation();
            const isOpen = ColorResolutionMenu.classList.contains("open");
            CloseAllPopupMenus(ColorResolutionMenu.id);
            if (!isOpen) {
                ColorResolutionMenu.classList.add("open");
                ColorResolutionButton.classList.add("active");
            } else {
                ColorResolutionMenu.classList.remove("open");
                ColorResolutionButton.classList.remove("active");
            }
        });

        document.querySelectorAll(".color-res-option").forEach(btn => {
            btn.addEventListener("click", (ev) => {
                const res = Number((ev.currentTarget as HTMLElement).getAttribute("data-res") || "100");
                SetColorResolution(res);
                document.querySelectorAll(".color-res-option").forEach(b => b.classList.remove("toggled"));
                (ev.currentTarget as HTMLElement).classList.add("toggled");
                ColorResolutionMenu.classList.remove("open");
                ColorResolutionButton.classList.remove("active");
            });
        });
    }

    if (CmdPromptButton) {
        CmdPromptButton.addEventListener("click", async () => {
            if (ViewerApp.ViewOnlyMode) {
                ShowToast("View-only mode is enabled.");
                return;
            }
            await ViewerApp.ViewerHubConnection.LaunchDiagnosticTool("cmd");
        });
    }

    if (CompMgmtButton) {
        CompMgmtButton.addEventListener("click", async () => {
            if (ViewerApp.ViewOnlyMode) {
                ShowToast("View-only mode is enabled.");
                return;
            }
            await ViewerApp.ViewerHubConnection.LaunchDiagnosticTool("compmgmt");
        });
    }

    if (TaskManagerButton) {
        TaskManagerButton.addEventListener("click", async () => {
            if (ViewerApp.ViewOnlyMode) {
                ShowToast("View-only mode is enabled.");
                return;
            }
            await ViewerApp.ViewerHubConnection.LaunchDiagnosticTool("taskmgr");
        });
    }

    if (ServicesButton) {
        ServicesButton.addEventListener("click", async () => {
            if (ViewerApp.ViewOnlyMode) {
                ShowToast("View-only mode is enabled.");
                return;
            }
            await ViewerApp.ViewerHubConnection.LaunchDiagnosticTool("services");
        });
    }

    if (RebootDeviceButton) {
        RebootDeviceButton.addEventListener("click", () => {
            if (ViewerApp.ViewOnlyMode) {
                ShowToast("View-only mode is enabled.");
                return;
            }
            if (RebootConfirmModal) {
                RebootConfirmModal.classList.remove("d-none");
            }
        });
    }

    if (CancelRebootButton) {
        CancelRebootButton.addEventListener("click", () => {
            if (RebootConfirmModal) {
                RebootConfirmModal.classList.add("d-none");
            }
        });
    }

    if (ConfirmRebootButton) {
        ConfirmRebootButton.addEventListener("click", async () => {
            if (RebootConfirmModal) {
                RebootConfirmModal.classList.add("d-none");
            }
            await ViewerApp.ViewerHubConnection.RebootDevice();
        });
    }

    const toggleCategoryMenu = (btn: HTMLButtonElement | null, menu: HTMLDivElement | null) => {
        if (!btn || !menu) return;
        const isOpen = menu.classList.contains("open");
        CloseAllPopupMenus(menu.id);
        if (!isOpen) {
            menu.classList.add("open");
            btn.classList.add("active");
            if (menu.id === "diagMoreMenu") {
                const sInput = document.getElementById("quickLaunchSearchInput") as HTMLInputElement | null;
                if (sInput) {
                    setTimeout(() => sInput.focus(), 60);
                }
            }
        } else {
            menu.classList.remove("open");
            btn.classList.remove("active");
        }
    };


    const dispBtn = (document.getElementById("displayDropdownBtn") as HTMLButtonElement) || DisplayDropdownBtn;
    const dispMenu = (document.getElementById("displayMoreMenu") as HTMLDivElement) || DisplayMoreMenu;
    if (dispBtn && dispMenu) {
        dispBtn.addEventListener("click", (ev) => {
            ev.stopPropagation();
            toggleCategoryMenu(dispBtn, dispMenu);
        });
    }

    const inpBtn = (document.getElementById("inputDropdownBtn") as HTMLButtonElement) || InputDropdownBtn;
    const inpMenu = (document.getElementById("inputMoreMenu") as HTMLDivElement) || InputMoreMenu;
    if (inpBtn && inpMenu) {
        inpBtn.addEventListener("click", (ev) => {
            ev.stopPropagation();
            toggleCategoryMenu(inpBtn, inpMenu);
        });
    }

    // ManageEngine Style Quick Launch & Diagnostics Panel Handling
    const searchInput = document.getElementById("quickLaunchSearchInput") as HTMLInputElement | null;
    const clearSearchBtn = document.getElementById("quickLaunchClearSearch") as HTMLButtonElement | null;
    const emptySearchState = document.getElementById("meEmptySearch") as HTMLDivElement | null;
    const accordionGroups = document.querySelectorAll(".me-accordion-group");

    // Real-time Search Box
    if (searchInput) {
        searchInput.addEventListener("input", () => {
            const query = searchInput.value.trim().toLowerCase();
            if (clearSearchBtn) {
                if (query.length > 0) {
                    clearSearchBtn.classList.remove("d-none");
                } else {
                    clearSearchBtn.classList.add("d-none");
                }
            }

            let totalMatches = 0;

            accordionGroups.forEach(grp => {
                const groupEl = grp as HTMLElement;
                const items = groupEl.querySelectorAll(".me-tool-item");
                let groupMatches = 0;

                items.forEach(item => {
                    const itemEl = item as HTMLElement;
                    if (itemEl.getAttribute("data-os-hidden") === "true") {
                        itemEl.classList.add("d-none");
                        return;
                    }
                    const text = (itemEl.innerText || "").toLowerCase();
                    const toolName = (itemEl.getAttribute("data-tool") || "").toLowerCase();
                    const matches = query === "" || text.includes(query) || toolName.includes(query);

                    if (matches) {
                        itemEl.classList.remove("d-none");
                        groupMatches++;
                        totalMatches++;
                    } else {
                        itemEl.classList.add("d-none");
                    }
                });

                if (query === "") {
                    // Reset groups visibility
                    groupEl.classList.remove("d-none");
                    // Quick launch open by default, others closed
                    if (groupEl.getAttribute("data-group") === "quicklaunch") {
                        groupEl.classList.add("open");
                    } else {
                        groupEl.classList.remove("open");
                    }
                } else {
                    if (groupMatches > 0) {
                        groupEl.classList.remove("d-none");
                        groupEl.classList.add("open"); // Auto-expand matching groups
                    } else {
                        groupEl.classList.add("d-none");
                    }
                }
            });

            if (emptySearchState) {
                if (query !== "" && totalMatches === 0) {
                    emptySearchState.classList.remove("d-none");
                } else {
                    emptySearchState.classList.add("d-none");
                }
            }
        });

        if (clearSearchBtn) {
            clearSearchBtn.addEventListener("click", (e) => {
                e.stopPropagation();
                searchInput.value = "";
                searchInput.dispatchEvent(new Event("input"));
                searchInput.focus();
            });
        }
    }

    // Accordion Header Expansion / Collapse
    document.querySelectorAll(".me-accordion-header").forEach(header => {
        header.addEventListener("click", (e) => {
            e.stopPropagation();
            const group = header.closest(".me-accordion-group");
            if (group) {
                group.classList.toggle("open");
            }
        });
    });

    // Execution Context Pill Toggle ("Launch as System / User")
    const launchContextBtn = document.getElementById("launchContextBtn") as HTMLButtonElement | null;
    const launchContextMenu = document.getElementById("launchContextMenu") as HTMLDivElement | null;
    const launchContextText = document.getElementById("launchContextText") as HTMLElement | null;

    if (launchContextBtn && launchContextMenu) {
        launchContextBtn.addEventListener("click", (e) => {
            e.stopPropagation();
            launchContextMenu.classList.toggle("d-none");
        });

        document.querySelectorAll(".me-context-option").forEach(opt => {
            opt.addEventListener("click", (e) => {
                e.stopPropagation();
                const optionEl = opt as HTMLElement;
                const context = optionEl.getAttribute("data-context") || "System";
                document.querySelectorAll(".me-context-option").forEach(o => o.classList.remove("active"));
                optionEl.classList.add("active");
                if (launchContextText) {
                    launchContextText.innerText = context;
                }
                launchContextMenu.classList.add("d-none");
                ShowToast(`Execution context: ${context}`);
            });
        });
    }

    // Diagnostics & Admin Dropdown & Quick Launch Action Items
    document.querySelectorAll(".diag-menu-item, .me-tool-item").forEach(btn => {
        btn.addEventListener("click", async (ev) => {
            const el = ev.currentTarget as HTMLElement;
            const tool = el.getAttribute("data-tool");
            CloseAllPopupMenus(null);
            if (launchContextMenu) {
                launchContextMenu.classList.add("d-none");
            }

            const asSystem = (launchContextText?.innerText.trim().toLowerCase() !== "user");

            if (el.id === "menuCtrlAltDelBtn" || tool === "ctrlaltdel") {
                CtrlAltDelButton.click();
                return;
            }
            if (el.id === "menuRebootBtn" || tool === "restart" || tool === "reboot") {
                RebootDeviceButton.click();
                return;
            }
            if (el.id === "lockWorkstationButton" || tool === "lock") {
                if (ViewerApp.ViewOnlyMode) {
                    ShowToast("View-only mode is enabled.");
                    return;
                }
                ShowToast("Locking remote workstation...");
                await ViewerApp.ViewerHubConnection.LaunchDiagnosticTool("lock", asSystem);
                return;
            }
            if (el.id === "logoffUserButton" || tool === "logoff") {
                if (ViewerApp.ViewOnlyMode) {
                    ShowToast("View-only mode is enabled.");
                    return;
                }
                ShowToast("Signing out remote session...");
                await ViewerApp.ViewerHubConnection.LaunchDiagnosticTool("logoff", asSystem);
                return;
            }

            if (tool) {
                if (ViewerApp.ViewOnlyMode) {
                    ShowToast("View-only mode is enabled.");
                    return;
                }
                const label = el.querySelector("span")?.innerText || tool;
                ShowToast(`Launching ${label} (${asSystem ? "System" : "Current User"})...`);
                await ViewerApp.ViewerHubConnection.LaunchDiagnosticTool(tool, asSystem);
            }
        });
    });

    // Display & Sessions Dropdown Menu Items
    document.querySelectorAll(".display-menu-item").forEach(btn => {
        btn.addEventListener("click", (ev) => {
            const el = ev.currentTarget as HTMLElement;
            CloseAllPopupMenus(null);

            if (el.id === "moreScaleStretchBtn") {
                SetScreenScale("stretch");
                ShowToast("Display stretched to window.");
                return;
            }
            if (el.id === "moreRedrawScreenBtn") {
                ShowToast("Requesting screen refresh...");
                const now = Date.now();
                ViewerApp.MessageSender.SendFrameReceived(now);
                return;
            }
        });
    });

    // Input & Sharing Dropdown Menu Items
    document.querySelectorAll(".input-menu-item").forEach(btn => {
        btn.addEventListener("click", async (ev) => {
            const el = ev.currentTarget as HTMLElement;
            CloseAllPopupMenus(null);

            if (el.id === "moreVirtualKeyboardBtn") {
                if (TouchKeyboardInput) {
                    TouchKeyboardInput.focus();
                    ShowToast("Touch keyboard active.");
                }
                return;
            }
            if (el.id === "sendAltTabBtn") {
                if (ViewerApp.ViewOnlyMode) {
                    ShowToast("View-only mode is enabled.");
                    return;
                }
                ShowToast("Sent Alt + Tab");
                await ViewerApp.MessageSender.SendKeyDown("Alt");
                await ViewerApp.MessageSender.SendKeyDown("Tab");
                await ViewerApp.MessageSender.SendKeyUp("Tab");
                await ViewerApp.MessageSender.SendKeyUp("Alt");
                await ViewerApp.MessageSender.SendSetKeyStatesUp();
                return;
            }
            if (el.id === "sendWinKeyBtn") {
                if (ViewerApp.ViewOnlyMode) {
                    ShowToast("View-only mode is enabled.");
                    return;
                }
                ShowToast("Sent Windows Key");
                await ViewerApp.MessageSender.SendKeyDown("Meta");
                await ViewerApp.MessageSender.SendKeyUp("Meta");
                await ViewerApp.MessageSender.SendSetKeyStatesUp();
                return;
            }
            if (el.id === "sendCtrlShiftEscBtn") {
                if (ViewerApp.ViewOnlyMode) {
                    ShowToast("View-only mode is enabled.");
                    return;
                }
                ShowToast("Sent Ctrl + Shift + Esc");
                await ViewerApp.MessageSender.SendKeyDown("Control");
                await ViewerApp.MessageSender.SendKeyDown("Shift");
                await ViewerApp.MessageSender.SendKeyDown("Escape");
                await ViewerApp.MessageSender.SendKeyUp("Escape");
                await ViewerApp.MessageSender.SendKeyUp("Shift");
                await ViewerApp.MessageSender.SendKeyUp("Control");
                await ViewerApp.MessageSender.SendSetKeyStatesUp();
                return;
            }
            if (el.id === "sendEscBtn") {
                if (ViewerApp.ViewOnlyMode) {
                    ShowToast("View-only mode is enabled.");
                    return;
                }
                ShowToast("Sent Escape");
                await ViewerApp.MessageSender.SendKeyDown("Escape");
                await ViewerApp.MessageSender.SendKeyUp("Escape");
                await ViewerApp.MessageSender.SendSetKeyStatesUp();
                return;
            }
        });
    });

    window.addEventListener("click", (e: MouseEvent) => {
        const target = e.target as HTMLElement;
        if (!target.closest("#launchContextBtn") && !target.closest("#launchContextMenu")) {
            if (launchContextMenu) {
                launchContextMenu.classList.add("d-none");
            }
        }
        if (!target.closest(".popup-menu") && !target.closest(".category-dropdown-btn") && !target.closest(".tool-list-btn") && !target.closest(".diag-action-card")) {
            CloseAllPopupMenus(null);
        }
    });
    FullScreenButton.addEventListener("click", () => {
        FullScreenButton.classList.toggle("toggled");

        if (FullScreenButton.classList.contains("toggled")) {
            document.body.requestFullscreen();
        } else {
            document.exitFullscreen();
        }
    });
    BlockInputButton.addEventListener("click", async (ev) => {
        if (ViewerApp.ViewOnlyMode) {
            ShowToast("View-only mode is enabled.");
            return;
        }
        BlockInputButton.classList.toggle("toggled");
        const isBlocked = BlockInputButton.classList.contains("toggled");
        const blockLabel = document.getElementById("blockInputLabel");
        if (blockLabel) {
            if (isBlocked) {
                blockLabel.classList.remove("d-none");
            } else {
                blockLabel.classList.add("d-none");
            }
        }
        ShowToast(isBlocked ? "Remote input blocked." : "Remote input unblocked.");
        await ViewerApp.MessageSender.SendToggleBlockInput(isBlocked);
    });
    InviteButton.addEventListener("click", async () => {
        let url;
        if (ViewerApp.Mode == RemoteControlMode.Attended) {
            url = `${location.origin}${location.pathname}?sessionId=${encodeURIComponent(ViewerApp.SessionId)}`;
        } else {
            url = `${location.origin}${location.pathname}?mode=Unattended&sessionId=${encodeURIComponent(ViewerApp.SessionId)}#accessKey=${encodeURIComponent(ViewerApp.AccessKey)}`;
        }
        try {
            await navigator.clipboard?.writeText(url);
            ShowToast("Link copied to clipboard.");
        } catch {
            ShowToast("Unable to copy invite link to clipboard.");
        }
    });
    KeyboardButton.addEventListener("click", (ev) => {
        CloseAllPopupMenus(null);
        KeyboardButton.classList.toggle("toggled");
        if (KeyboardButton.classList.contains("toggled")) {
            TouchKeyboardInput.focus();
        }
        else {
            TouchKeyboardInput.blur();
        }
    });

    const updateSidebarState = (isOpen: boolean) => {
        if (ViewerRightSidebar) {
            if (isOpen) {
                ViewerRightSidebar.classList.add("open");
            } else {
                ViewerRightSidebar.classList.remove("open");
            }
        }
        if (WorkAreaGrid) {
            if (isOpen) {
                WorkAreaGrid.classList.add("sidebar-open");
            } else {
                WorkAreaGrid.classList.remove("sidebar-open");
            }
        }
        UpdateScreenViewerSize();
        // Recalculate after CSS 0.28s transition completes
        setTimeout(UpdateScreenViewerSize, 50);
        setTimeout(UpdateScreenViewerSize, 300);
    };

    if (window.ResizeObserver && ScreenViewerWrapper) {
        const resizeObs = new ResizeObserver(() => {
            UpdateScreenViewerSize();
        });
        resizeObs.observe(ScreenViewerWrapper);
    }
    window.addEventListener("resize", () => {
        UpdateScreenViewerSize();
    });

    if (SidebarToggleBtn) {
        SidebarToggleBtn.addEventListener("click", (ev) => {
            ev.stopPropagation();
            if (ViewerRightSidebar) {
                const willOpen = !ViewerRightSidebar.classList.contains("open");
                updateSidebarState(willOpen);
            }
        });
    }

    if (SidebarCloseBtn) {
        SidebarCloseBtn.addEventListener("click", (ev) => {
            ev.stopPropagation();
            updateSidebarState(false);
        });
    }

    if (ViewerRightSidebar) {
        // Prevent canvas input events from firing when technician clicks/drags in sidebar
        const stopProp = (e: Event) => e.stopPropagation();
        ViewerRightSidebar.addEventListener("mousedown", stopProp);
        ViewerRightSidebar.addEventListener("mouseup", stopProp);
        ViewerRightSidebar.addEventListener("pointerdown", stopProp);
        ViewerRightSidebar.addEventListener("pointerup", stopProp);
        ViewerRightSidebar.addEventListener("touchstart", stopProp);
        ViewerRightSidebar.addEventListener("touchend", stopProp);
    }

    if (MenuButton) {
        MenuButton.addEventListener("click", (ev) => {
            if (MenuFrame) {
                MenuFrame.classList.toggle("open");
            }
            MenuButton.classList.toggle("open");

            if (MenuFrame?.classList.contains("open")) {
                BetaPillPullDown?.classList.add("d-none");
            } else {
                BetaPillPullDown?.classList.remove("d-none");
            }
            CloseAllPopupMenus(null);
        });
    }

    if (MetricsButton) {
        MetricsButton.addEventListener("click", () => {
            MetricsFrame?.classList.toggle("d-none");
        });
    }

    ScreenViewer.addEventListener("pointerup", async ev => {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }

        const percentX = ev.offsetX / ScreenViewer.clientWidth;
        const percentY = ev.offsetY / ScreenViewer.clientHeight;

        if (longPressStarted && !isDragging) {
            await ViewerApp.MessageSender.SendMouseDown(2, percentX, percentY);
            await ViewerApp.MessageSender.SendMouseUp(2, percentX, percentY);
        }

        if (longPressStarted && isDragging) {
            // If we're dragging, we need to send a mouse up event.
            await ViewerApp.MessageSender.SendMouseUp(0, percentX, percentY);
        }

        resetTouchState();
    });

    ScreenViewer.addEventListener("pointercancel", ev => {
        resetTouchState();
    });

    ScreenViewer.addEventListener("pointerout", ev => {
        resetTouchState();
    });

    ScreenViewer.addEventListener("pointerleave", ev => {
        resetTouchState();
    });

    ScreenViewer.addEventListener("touchmove", async function (e: TouchEvent) {
        currentTouchCount = e.touches.length;

        if (longPressStarted || isDragging) {
            e.preventDefault();
        }

        if (e.touches.length == 1 && longPressStarted && !isDragging) {
            e.stopPropagation();

            if (ViewerApp.ViewOnlyMode) {
                return;
            }

            const rect = ScreenViewer.getBoundingClientRect();
            const offsetX = e.touches[0].pageX - rect.left;
            const offsetY = e.touches[0].pageY - rect.top;

            const moveDistance = GetDistanceBetween(
                longPressStartOffsetX,
                longPressStartOffsetY,
                offsetX,
                offsetY
            );

            if (moveDistance > 5) {
                isDragging = true;
                // Move the mouse to the initial touch point to start the drag operation.
                const percentX = longPressStartOffsetX / ScreenViewer.clientWidth;
                const percentY = longPressStartOffsetY / ScreenViewer.clientHeight;
                await ViewerApp.MessageSender.SendMouseMove(percentX, percentY);
                await ViewerApp.MessageSender.SendMouseDown(0, percentX, percentY);
            }
            return;
        }

        if (isDragging) {
            e.stopPropagation();

            if (ViewerApp.ViewOnlyMode) {
                return;
            }

            var screenViewerLeft = ScreenViewer.getBoundingClientRect().left;
            var screenViewerTop = ScreenViewer.getBoundingClientRect().top;
            var pagePercentX =
                (e.touches[0].pageX - screenViewerLeft) / ScreenViewer.clientWidth;
            var pagePercentY =
                (e.touches[0].pageY - screenViewerTop) / ScreenViewer.clientHeight;
            ViewerApp.MessageSender.SendMouseMove(pagePercentX, pagePercentY);

            return;
        }

        if (e.touches.length == 2) {
            const touchMove1 = lastScrollTouchY1 - e.touches[0].pageY;
            const touchMove2 = lastScrollTouchY2 - e.touches[1].pageY;

            if (!isPinchZooming && (isScrolling || touchMove1 * touchMove2 > 0)) {
                // Both touch points are moving in the same direction.  We're doing a scroll.

                if (!isScrolling) {
                    // If this is the start of scrolling, move the mouse to our touch point so
                    // the scroll wheel action will target the intended element on screen.
                    var screenViewerLeft = ScreenViewer.getBoundingClientRect().left;
                    var screenViewerTop = ScreenViewer.getBoundingClientRect().top;
                    var pagePercentX =
                        (e.touches[0].pageX - screenViewerLeft) / ScreenViewer.clientWidth;
                    var pagePercentY =
                        (e.touches[0].pageY - screenViewerTop) / ScreenViewer.clientHeight;
                    await ViewerApp.MessageSender.SendMouseMove(
                        pagePercentX,
                        pagePercentY
                    );
                }

                isScrolling = true;
                if (Date.now() - lastScrollTime < 100) {
                    return;
                }
                lastScrollTime = Date.now();
                const yMove = Math.max(-1, Math.min(touchMove1, 1));
                await ViewerApp.MessageSender.SendMouseWheel(0, yMove);
                lastScrollTouchY1 = e.touches[0].pageY;
                return;
            }

            const pinchPoint1 = {
                X: e.touches[0].pageX,
                Y: e.touches[0].pageY,
                IsEmpty: false,
            };
            const pinchPoint2 = {
                X: e.touches[1].pageX,
                Y: e.touches[1].pageY,
                IsEmpty: false,
            };
            const pinchDistance = GetDistanceBetween(
                pinchPoint1.X,
                pinchPoint1.Y,
                pinchPoint2.X,
                pinchPoint2.Y
            );

            const pinchCenterX = (pinchPoint1.X + pinchPoint2.X) / 2;
            const pinchCenterY = (pinchPoint1.Y + pinchPoint2.Y) / 2;

            ScreenViewerWrapper.scrollBy(
                lastPinchCenterX - pinchCenterX,
                lastPinchCenterY - pinchCenterY
            );

            lastPinchCenterX = pinchCenterX;
            lastPinchCenterY = pinchCenterY;

            if (Math.abs(pinchDistance - lastPinchDistance) > 5) {
                isPinchZooming = true;
                if (FitToScreenButton.classList.contains("toggled")) {
                    FitToScreenButton.click();
                }

                const currentWidth = ScreenViewer.clientWidth;
                const currentHeight = ScreenViewer.clientHeight;

                const clientAdjustedScrollLeftPercent =
                    (ScreenViewerWrapper.scrollLeft +
                        ScreenViewerWrapper.clientWidth * 0.5) /
                    ScreenViewerWrapper.scrollWidth;
                const clientAdjustedScrollTopPercent =
                    (ScreenViewerWrapper.scrollTop +
                        ScreenViewerWrapper.clientHeight * 0.5) /
                    ScreenViewerWrapper.scrollHeight;

                const currentWidthPercent = Number(ScreenViewer.style.width.slice(0, -1));
                let newWidthPercent = Math.max(
                    100,
                    currentWidthPercent +
                    (pinchDistance - lastPinchDistance) * (currentWidthPercent / 100)
                );
                newWidthPercent = Math.min(5000, newWidthPercent);
                ScreenViewer.style.width = String(newWidthPercent) + "%";

                const heightChange = ScreenViewer.clientHeight - currentHeight;
                const widthChange = ScreenViewer.clientWidth - currentWidth;

                const pinchAdjustX = pinchCenterX / window.innerWidth - 0.5;
                const pinchAdjustY = pinchCenterY / window.innerHeight - 0.5;

                const scrollByX =
                    widthChange *
                    (clientAdjustedScrollLeftPercent +
                        (pinchAdjustX * ScreenViewerWrapper.clientWidth) /
                        ScreenViewerWrapper.scrollWidth);
                const scrollByY =
                    heightChange *
                    (clientAdjustedScrollTopPercent +
                        (pinchAdjustY * ScreenViewerWrapper.clientHeight) /
                        ScreenViewerWrapper.scrollHeight);

                ScreenViewerWrapper.scrollBy(scrollByX, scrollByY);

                lastPinchDistance = pinchDistance;
            }
            return;
        }
    });

    ScreenViewer.addEventListener("pointerdown", function (e: PointerEvent) {
        currentPointerDevice = e.pointerType;
    });

    ScreenViewer.addEventListener("pointerenter", function (e: PointerEvent) {
        currentPointerDevice = e.pointerType;
    });

    ScreenViewer.addEventListener("pointermove", function (e: PointerEvent) {
        currentPointerDevice = e.pointerType;
    });


    ScreenViewer.addEventListener("mousemove", async function (e: MouseEvent) {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }

        if (pointerMoveTimeout > -1) {
            clearTimeout(pointerMoveTimeout);
        }

        const percentX = e.offsetX / ScreenViewer.clientWidth;
        const percentY = e.offsetY / ScreenViewer.clientHeight;
        const now = Date.now();

        // Throttle mouse movements so we're not sending too many messages rapidly.
        // The timeout ensures that the last movement still gets sent.
        if (now - lastPointerMove < 50) {
            pointerMoveTimeout = setTimeout(async () => {
                await ViewerApp.MessageSender.SendMouseMove(percentX, percentY);
            }, 60);
            return;
        }

        lastPointerMove = now;
        await ViewerApp.MessageSender.SendMouseMove(percentX, percentY);
    });

    ScreenViewer.addEventListener("mousedown", async function (e: MouseEvent) {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }

        const percentX = e.offsetX / ScreenViewer.clientWidth;
        const percentY = e.offsetY / ScreenViewer.clientHeight;
        await ViewerApp.MessageSender.SendMouseDown(e.button, percentX, percentY);
    });

    ScreenViewer.addEventListener("mouseup", async function (e: MouseEvent) {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }

        const percentX = e.offsetX / ScreenViewer.clientWidth;
        const percentY = e.offsetY / ScreenViewer.clientHeight;
        await ViewerApp.MessageSender.SendMouseUp(e.button, percentX, percentY);
    });

    window.addEventListener("mouseup", async function (e: MouseEvent) {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }

        if (e.target !== ScreenViewer) {
            const rect = ScreenViewer.getBoundingClientRect();
            if (rect.width > 0 && rect.height > 0) {
                const percentX = Math.min(Math.max((e.clientX - rect.left) / rect.width, 0), 1);
                const percentY = Math.min(Math.max((e.clientY - rect.top) / rect.height, 0), 1);
                await ViewerApp.MessageSender.SendMouseUp(e.button, percentX, percentY);
            }
        }
    });

    ScreenViewer.addEventListener("mouseleave", async () => {
        if (pointerMoveTimeout > -1) {
            clearTimeout(pointerMoveTimeout);
            pointerMoveTimeout = -1;
        }
        if (isDragging) {
            isDragging = false;
            await ViewerApp.MessageSender.SendSetKeyStatesUp();
        }
    });

    window.addEventListener("blur", async () => {
        if (pointerMoveTimeout > -1) {
            clearTimeout(pointerMoveTimeout);
            pointerMoveTimeout = -1;
        }
        isDragging = false;
        await ViewerApp.MessageSender.SendSetKeyStatesUp();
    });

    ScreenViewer.addEventListener("touchstart", function (e: TouchEvent) {
        currentTouchCount = e.touches.length;

        if (currentTouchCount == 2) {
            lastScrollTouchY1 = e.touches[0].pageY;
            lastScrollTouchY2 = e.touches[1].pageY;
            startPinchPoint1 = {
                X: e.touches[0].pageX,
                Y: e.touches[0].pageY,
                IsEmpty: false,
            };
            startPinchPoint2 = {
                X: e.touches[1].pageX,
                Y: e.touches[1].pageY,
                IsEmpty: false,
            };
            lastPinchDistance = GetDistanceBetween(
                startPinchPoint1.X,
                startPinchPoint1.Y,
                startPinchPoint2.X,
                startPinchPoint2.Y
            );
            lastPinchCenterX = (startPinchPoint1.X + startPinchPoint2.X) / 2;
            lastPinchCenterY = (startPinchPoint1.Y + startPinchPoint2.Y) / 2;
        }
        isDragging = false;
        const focusedInput = document.querySelector(
            "input:focus"
        ) as HTMLInputElement;

        if (focusedInput) {
            focusedInput.blur();
        }
    });


    ScreenViewer.addEventListener("touchend", async function (e: TouchEvent) {
        currentTouchCount = e.touches.length;

        if (currentTouchCount == 0) {
            isPinchZooming = false;
            isScrolling = false;
            lastScrollTouchY1 = null;
            lastScrollTouchY2 = null;
            startPinchPoint1 = null;
            startPinchPoint2 = null;
        }

        const percentX =
            (e.changedTouches[0].pageX - ScreenViewer.getBoundingClientRect().left) /
            ScreenViewer.clientWidth;
        const percentY =
            (e.changedTouches[0].pageY - ScreenViewer.getBoundingClientRect().top) /
            ScreenViewer.clientHeight;

        if (longPressStarted && !isDragging && !ViewerApp.ViewOnlyMode) {
            await ViewerApp.MessageSender.SendMouseDown(2, percentX, percentY);
            await ViewerApp.MessageSender.SendMouseUp(2, percentX, percentY);
        }

        if (isDragging && !ViewerApp.ViewOnlyMode) {
            await ViewerApp.MessageSender.SendMouseUp(0, percentX, percentY);
        }

        longPressStarted = false;
        isDragging = false;
    });

    ScreenViewer.addEventListener("contextmenu", async (ev) => {
        ev.preventDefault();

        if (ViewerApp.ViewOnlyMode) {
            return;
        }

        if (currentPointerDevice == "touch") {
            // We're either starting a right-click or left-button drag.
            // Either way, we'll move the cursor to the initial touch point.
            const percentX =
                (ev.pageX - ScreenViewer.getBoundingClientRect().left) /
                ScreenViewer.clientWidth;
            const percentY =
                (ev.pageY - ScreenViewer.getBoundingClientRect().top) /
                ScreenViewer.clientHeight;
            await ViewerApp.MessageSender.SendMouseMove(percentX, percentY);

            longPressStarted = true;
            longPressStartOffsetX = ev.offsetX;
            longPressStartOffsetY = ev.offsetY;
        }
    });

    ScreenViewer.addEventListener("wheel", async function (e: WheelEvent) {
        e.preventDefault();
        if (ViewerApp.ViewOnlyMode) {
            return;
        }
        await ViewerApp.MessageSender.SendMouseWheel(e.deltaX, e.deltaY);
    });

    TouchKeyboardInput.addEventListener("keydown", async (ev) => {
        if ((ev.key === "Enter" || ev.key === "Backspace") && !ev.isComposing && ev.keyCode !== 229) {
            await ViewerApp.MessageSender.SendKeyPress(ev.key);
        }
    });

    TouchKeyboardInput.addEventListener("input", async (ev) => {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }

        const text = TouchKeyboardInput.value;
        TouchKeyboardInput.value = "";

        await ViewerApp.MessageSender.SendTextTransfer(text, true);
    });

    TouchKeyboardInput.addEventListener("blur", () => {
        if (KeyboardButton.classList.contains("toggled")) {
            TouchKeyboardInput.focus();
        }
    });

    WindowsSessionMenuButton.addEventListener("click", async (ev) => {
        ev.stopPropagation();
        const isOpen = WindowsSessionMenu.classList.contains("open");
        CloseAllPopupMenus(WindowsSessionMenu.id);

        if (!isOpen) {
            WindowsSessionMenu.classList.add("open");
            WindowsSessionMenuButton.classList.add("active");
            await ViewerApp.MessageSender.GetWindowsSessions();
        } else {
            WindowsSessionMenu.classList.remove("open");
            WindowsSessionMenuButton.classList.remove("active");
        }
    });
    WindowsSessionSelect.addEventListener("click", (ev) => {
        ev.stopPropagation();
    });
    WindowsSessionSelect.addEventListener("focus", async () => {
        await ViewerApp.MessageSender.GetWindowsSessions();
    });
    WindowsSessionSelect.addEventListener("change", async () => {
        SetStatusMessage("Switching sessions");
        ShowToast("Switching sessions");
        WindowsSessionMenu.classList.remove("open");
        WindowsSessionMenuButton.classList.remove("active");
        await ViewerApp.MessageSender.ChangeWindowsSession(
            Number(WindowsSessionSelect.selectedOptions[0].value)
        );
    });

    window.addEventListener("keydown", async function (e) {
        if (
            document.querySelector("input:focus") ||
            document.querySelector("textarea:focus")
        ) {
            return;
        }
        if (ViewerApp.ViewOnlyMode) {
            return;
        }
        if (!e.ctrlKey || !e.shiftKey || e.key.toLowerCase() != "i") {
            e.preventDefault();
        }
        await ViewerApp.MessageSender.SendKeyDown(e.key);
    });
    window.addEventListener("keyup", async function (e) {
        if (
            document.querySelector("input:focus") ||
            document.querySelector("textarea:focus")
        ) {
            return;
        }
        e.preventDefault();
        if (ViewerApp.ViewOnlyMode) {
            return;
        }
        await ViewerApp.MessageSender.SendKeyUp(e.key);
    });

    window.addEventListener("blur", async () => {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }
        await ViewerApp.MessageSender.SendSetKeyStatesUp();
    });

    window.addEventListener("focus", async () => {
        if (ViewerApp.ViewOnlyMode) {
            return;
        }
        await ViewerApp.MessageSender.SendSetKeyStatesUp();
    });

    window.addEventListener("touchstart", () => {
        KeyboardButton.classList.remove("d-none");
    });

    window.ondragover = function (e) {
        e.preventDefault();
        e.dataTransfer.dropEffect = "copy";
    };
    window.ondrop = function (e) {
        e.preventDefault();
        if (e.dataTransfer.files.length < 1) {
            return;
        }
        UploadFiles(e.dataTransfer.files);
    };
}

function resetTouchState() {
    longPressStarted = false;
    isDragging = false;
    isPinchZooming = false;
    isScrolling = false;
}


