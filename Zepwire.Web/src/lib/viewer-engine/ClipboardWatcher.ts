import { ViewerApp } from "./App";
import { ShowToast } from "./UI";

export class ClipboardWatcher {
    ClipboardTimer: number = 0;
    LastClipboardText: string = "";
    NewClipboardText: string | null = null;

    async WatchClipboard() {
        // Automatic 500ms background clipboard polling is intentionally disabled
        // to prevent silent clipboard exfiltration. Clipboard transfers require explicit user action.
        return;
    }

    async SyncClipboardOnce() {
        if (ViewerApp.ViewOnlyMode) {
            ShowToast("Clipboard transfer is disabled in view-only mode.");
            return;
        }
        if (
            location.protocol !== "https:" &&
            location.hostname !== "localhost" &&
            location.hostname !== "127.0.0.1"
        ) {
            ShowToast("Clipboard API requires HTTPS or localhost.");
            return;
        }
        if (!navigator.clipboard?.readText) {
            ShowToast("Clipboard API not supported.");
            return;
        }
        const text = await navigator.clipboard.readText();
        this.LastClipboardText = text;
        await ViewerApp.MessageSender.SendTextTransfer(text, false);
        ShowToast("Clipboard synced.");
    }

    async SetClipboardText(text: string) {
        if (ViewerApp.ViewOnlyMode || text === this.LastClipboardText) {
            return;
        }

        this.LastClipboardText = text;
        this.NewClipboardText = text;
        if (navigator.clipboard?.writeText && document.hasFocus()) {
            try {
                await navigator.clipboard.writeText(text);
                this.NewClipboardText = null;
                ShowToast("Clipboard updated.");
            } catch {
                // Ignore if clipboard write is blocked outside user gesture
            }
        }
    }
}
