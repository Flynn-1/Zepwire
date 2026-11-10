/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

import { ScreenViewer } from "./UI";
import { ViewerApp } from "./App";
import { Subject } from "@microsoft/signalr";

export class SessionRecorder {
    private recorder: MediaRecorder;
    private subject: any;

    async Start() {
        if (!window["MediaRecorder"] || !ScreenViewer.captureStream) {
            console.warn("Session recording isn't supported on this browser.");
            return;
        }

        if (this.recorder && this.recorder.state != "inactive") {
            this.recorder.stop();
        }

        const stream = ScreenViewer.captureStream(8);
        let mimeType = 'video/webm;codecs=vp8';
        if (typeof MediaRecorder !== 'undefined' && !MediaRecorder.isTypeSupported(mimeType)) {
            mimeType = 'video/webm';
        }

        const options: MediaRecorderOptions = {
            mimeType: mimeType,
            videoBitsPerSecond: 350_000 // 350 kbps lightweight screen recording
        };

        this.subject = new (window as any)["signalR"].Subject();
        await ViewerApp.ViewerHubConnection.SendRecordingChunks(this.subject);

        this.recorder = new MediaRecorder(stream, options);
        
        this.recorder.ondataavailable = async (event) => {
            if (!event.data || event.data.size <= 0) {
                return;
            }

            const buffer = await event.data.arrayBuffer();

            for (let i = 0; i < buffer.byteLength; i += 50_000) {
                const chunk = buffer.slice(i, i + 50_000);
                const byteArray = new Uint8Array(chunk);
                this.subject.next(byteArray);
            }
        };

        this.recorder.start(1000);
    }

    Stop() {
        this.recorder?.stop();
        this.subject?.complete();
    }
}
