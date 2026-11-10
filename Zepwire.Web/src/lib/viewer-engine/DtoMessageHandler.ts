/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-unused-vars */

import * as UI from "./UI";
import { DtoType } from "./Enums/DtoType";
import { ViewerApp } from "./App";
import { ShowToast } from "./UI";
import { Sound } from "./Sound";
import {
    AudioSampleDto,
    ClipboardTextDto,
    CursorChangeDto,
    ScreenDataDto,
    ScreenSizeDto,
    FileDto,
    WindowsSessionsDto,
    DtoWrapper,
    SessionMetricsDto
} from "./Interfaces/Dtos";
import { ReceiveFile } from "./FileTransferService";
import { TryComplete } from "./DtoChunker";
import { decode } from "@msgpack/msgpack";

export class DtoMessageHandler {

    async ParseBinaryMessage(data: ArrayBuffer) {
        const wrapper = decode(data) as DtoWrapper;
        switch (wrapper.DtoType) {
            case DtoType.AudioSample:
                await this.HandleAudioSample(wrapper);
                break;
            case DtoType.ClipboardText:
                this.HandleClipboardText(wrapper);
                break;
            case DtoType.CursorChange:
                this.HandleCursorChange(wrapper);
                break;
            case DtoType.ScreenData:
                this.HandleScreenData(wrapper);
                break;
            case DtoType.ScreenSize:
                this.HandleScreenSize(wrapper)
                break;
            case DtoType.WindowsSessions:
                this.HandleWindowsSessions(wrapper)
                break;
            case DtoType.File:
                this.HandleFile(wrapper);
                break;
            case DtoType.SessionMetrics:
                await this.HandleSessionMetrics(wrapper);
                break;
            default:
                break;
        }
    }

    async HandleAudioSample(wrapper: DtoWrapper) {
        const audioSample = TryComplete<AudioSampleDto>(wrapper);

        if (!audioSample) {
            return;
        }

        await Sound.Play(audioSample.Buffer);
    }

    HandleClipboardText(wrapper: DtoWrapper) {
        const clipboardText = TryComplete<ClipboardTextDto>(wrapper);

        if (!clipboardText) {
            return;
        }

        ViewerApp.ClipboardWatcher.SetClipboardText(clipboardText.ClipboardText);
    }

    HandleCursorChange(wrapper: DtoWrapper) {
        const cursorChange = TryComplete<CursorChangeDto>(wrapper);

        if (!cursorChange) {
            return;
        }

        UI.UpdateCursor(cursorChange.ImageBytes, cursorChange.HotSpotX, cursorChange.HotSpotY, cursorChange.CssOverride);
    }

    HandleFile(wrapper: DtoWrapper) {
        const file = TryComplete<FileDto>(wrapper);

        if (!file) {
            return;
        }

        ReceiveFile(file);
    }

    HandleScreenData(wrapper: DtoWrapper) {
        const screenDataDto = TryComplete<ScreenDataDto>(wrapper);
        if (!screenDataDto) {
            return;
        }
        document.title = `${screenDataDto.MachineName} - Remote Control Session`;
        UI.ToggleConnectUI(false);
        UI.SetScreenSize(screenDataDto.ScreenWidth, screenDataDto.ScreenHeight);
        UI.UpdateDisplays(screenDataDto.SelectedDisplay, screenDataDto.DisplayNames);
        UI.SetScreenScale("fit");
    }

    HandleScreenSize(wrapper: DtoWrapper) {
        const screenSizeDto = TryComplete<ScreenSizeDto>(wrapper);
        if (!screenSizeDto) {
            return;
        }
        UI.SetScreenSize(screenSizeDto.Width, screenSizeDto.Height);
    }

    async HandleSessionMetrics(wrapper: DtoWrapper) {
        const metricsDto = TryComplete<SessionMetricsDto>(wrapper);

        if (!metricsDto) {
            return;
        }

        UI.UpdateMetrics(metricsDto);
    }

    HandleWindowsSessions(wrapper: DtoWrapper) {
        const windowsSessionsDto = TryComplete<WindowsSessionsDto>(wrapper);

        if (!windowsSessionsDto) {
            return;
        }

        UI.UpdateWindowsSessions(windowsSessionsDto.WindowsSessions);
    }
}
