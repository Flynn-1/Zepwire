import { ViewerApp } from "./App";
import { StreamingState } from "./Models/StreamingState";
import { Screen2DContext } from "./UI";
import { GetUint64 } from "./Utilities";

const FrameHeaderSize = 28;
const H264Sentinel = -1;

let h264Decoder: VideoDecoder | null = null;
let h264Width = 0;
let h264Height = 0;
let h264WaitingForKeyFrame = true;

function ensureH264Decoder(width: number, height: number): VideoDecoder | null {
    if (typeof VideoDecoder === "undefined") {
        return null;
    }

    if (h264Decoder && h264Decoder.state === "configured" && h264Width === width && h264Height === height) {
        return h264Decoder;
    }

    try {
        h264Decoder?.close();
    } catch {
        // Ignore errors when closing an already-closed decoder.
    }

    try {
        h264Decoder = new VideoDecoder({
            output: (frame: VideoFrame) => {
                try {
                    const canvas = Screen2DContext.canvas;
                    if (canvas.width !== frame.displayWidth || canvas.height !== frame.displayHeight) {
                        canvas.width = frame.displayWidth;
                        canvas.height = frame.displayHeight;
                    }
                    Screen2DContext.drawImage(frame, 0, 0, canvas.width, canvas.height);
                } finally {
                    frame.close();
                }
            },
            error: (err: DOMException) => {
                console.warn("WebCodecs H.264 decoder error; waiting for next keyframe.", err);
                h264WaitingForKeyFrame = true;
            }
        });

        h264Decoder.configure({
            codec: "avc1.42E028",
            codedWidth: width,
            codedHeight: height,
            hardwareAcceleration: "prefer-hardware",
            optimizeForLatency: true
        });
        h264Width = width;
        h264Height = height;
        h264WaitingForKeyFrame = true;
        return h264Decoder;
    } catch (err) {
        console.warn("Failed to initialize WebCodecs H.264 decoder.", err);
        h264Decoder = null;
        return null;
    }
}

export async function ProcessStream(streamingState: StreamingState): Promise<void> {
    if (streamingState.StreamEnded) {
        return;
    }

    try {
        const chunks = streamingState.ReceivedChunks.splice(0);
        streamingState.Buffer = new Blob([streamingState.Buffer, ...chunks] as BlobPart[]);

        while (true) {
            const bufferSize = streamingState.Buffer.size;

            if (bufferSize < FrameHeaderSize) {
                break;
            }

            const headerBlob = streamingState.Buffer.slice(0, FrameHeaderSize);
            const buffer = await headerBlob.arrayBuffer();

            const dataView = new DataView(buffer);
            const imageSize = dataView.getInt32(0, true);

            if (imageSize === H264Sentinel) {
                const payloadSize = dataView.getInt32(4, true);
                if (payloadSize <= 0 || bufferSize - FrameHeaderSize < payloadSize) {
                    break;
                }

                const width = dataView.getInt32(8, true);
                const height = dataView.getInt32(12, true);
                const flags = dataView.getInt32(16, true);
                const isKeyFrame = (flags & 1) !== 0;
                const timestamp = GetUint64(dataView, 20, true);

                const payloadBlob = streamingState.Buffer.slice(FrameHeaderSize, FrameHeaderSize + payloadSize);
                streamingState.Buffer = streamingState.Buffer.slice(FrameHeaderSize + payloadSize);

                const decoder = ensureH264Decoder(width, height);
                if (decoder) {
                    if (isKeyFrame) {
                        h264WaitingForKeyFrame = false;
                    }
                    if (!h264WaitingForKeyFrame) {
                        try {
                            const bytes = new Uint8Array(await payloadBlob.arrayBuffer());
                            decoder.decode(new EncodedVideoChunk({
                                type: isKeyFrame ? "key" : "delta",
                                timestamp: timestamp * 1000,
                                data: bytes
                            }));
                        } catch (decErr) {
                            console.warn("WebCodecs decode failed; waiting for next keyframe.", decErr);
                            h264WaitingForKeyFrame = true;
                        }
                    }
                }

                ViewerApp.MessageSender.SendFrameReceived(timestamp);
                continue;
            }

            if (bufferSize - FrameHeaderSize < imageSize) {
                break;
            }

            const imageX = dataView.getFloat32(4, true);
            const imageY = dataView.getFloat32(8, true);
            const imageWidth = dataView.getFloat32(12, true);
            const imageHeight = dataView.getFloat32(16, true);
            const timestamp = GetUint64(dataView, 20, true);

            const imageBlob = streamingState.Buffer.slice(FrameHeaderSize, FrameHeaderSize + imageSize);

            const bitmap = await createImageBitmap(imageBlob);

            Screen2DContext.drawImage(bitmap,
                imageX,
                imageY,
                imageWidth,
                imageHeight);

            bitmap.close();

            streamingState.Buffer = streamingState.Buffer.slice(FrameHeaderSize + imageSize);

            ViewerApp.MessageSender.SendFrameReceived(timestamp);
        }
    }
    catch (ex) {
        console.error("Capture processing error.  Resetting stream buffer.", ex);
        streamingState.Buffer = new Blob();
        h264WaitingForKeyFrame = true;
    }
    finally {
        requestAnimationFrame(() => {
            ProcessStream(streamingState);
        });
    }
}
