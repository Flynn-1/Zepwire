import { FileTransferProgress, FileTransferInput, FileTransferNameSpan, ConfirmModal, ShowToast } from "./UI";
import { ViewerApp } from "./App";
import { FileDto } from "./Interfaces/Dtos";

const PartialDownloads: Record<string, Array<Uint8Array>> = {};

export function sanitizeDownloadFileName(rawFileName: string | null | undefined): string {
    const cleaned = String(rawFileName ?? "")
        // Strip path components (Unix & Windows separators) and control characters
        .split(/[\\/]/).pop() ?? "";
    const withoutControls = Array.from(cleaned)
        .filter((ch) => {
            const code = ch.charCodeAt(0);
            return code > 0x1f && code !== 0x7f;
        })
        .join("")
        .replace(/[<>:"|?*]/g, "_")
        .replace(/^[.\s]+|[.\s]+$/g, "");

    return withoutControls.length > 0 ? withoutControls.slice(0, 255) : "downloaded_file";
}

export async function UploadFiles(fileList: FileList) {
    if (!FileTransferProgress.parentElement.hasAttribute("hidden")) {
        FileTransferInput.value = null;
        ShowToast("File transfer already in progress.");
        return;
    }
    ShowToast("File upload started");
    FileTransferProgress.value = 0;
    FileTransferProgress.parentElement.removeAttribute("hidden");

    try {
        for (let i = 0; i < fileList.length; i++) {
            FileTransferNameSpan.textContent = fileList[i].name;
            const buffer = await fileList[i].arrayBuffer();
            await ViewerApp.MessageSender.SendFile(new Uint8Array(buffer), fileList[i].name);
        }
        ShowToast("File upload completed.");
    }
    catch {
        ShowToast("File upload failed.");
    }
    FileTransferInput.value = null;
    FileTransferProgress.parentElement.setAttribute("hidden", "hidden");
}

export async function ReceiveFile(file: FileDto) {
    const safeFileName = sanitizeDownloadFileName(file.FileName);

    if (file.StartOfFile) {
        ShowToast(`Incoming file from remote device: ${safeFileName}`);
    }

    let partial = PartialDownloads[file.MessageId];
    if (!partial) {
        partial = new Array<Uint8Array>();
        PartialDownloads[file.MessageId] = partial;
    }

    if (file.Buffer) {
        partial.push(file.Buffer);
    }

    if (file.EndOfFile) {
        delete PartialDownloads[file.MessageId];
        const blob = new Blob(partial as BlobPart[], { type: 'application/octet-stream' });
        const sizeKb = (blob.size / 1024).toFixed(1);
        const confirmed = await ConfirmModal(
            "Confirm File Download",
            `The remote endpoint sent "${safeFileName}" (${sizeKb} KB). Do you want to save this file to your computer?`,
            "Save File"
        );
        if (!confirmed) {
            ShowToast(`Declined file download: ${safeFileName}`);
            return;
        }

        const url = window.URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.style.display = 'none';
        link.href = url;
        link.download = safeFileName;
        document.body.appendChild(link);
        link.click();
        setTimeout(() => {
            document.body.removeChild(link);
            window.URL.revokeObjectURL(url);
        }, 100);
    }
}
