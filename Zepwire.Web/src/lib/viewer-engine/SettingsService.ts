import { RemoteControlViewerOptions } from "./Interfaces/Dtos";
import { Settings } from "./Interfaces/Settings";

const defaultSettings = {
    DisplayName: "",
    ViewerOptions: {
        ShouldRecordSession: false
    } as RemoteControlViewerOptions
} as Settings;


export function GetSettings(): Settings {
    try {
        const settings = localStorage.getItem("Viewer_Settings");
        if (settings) {
            return JSON.parse(settings);
        }
    }
    catch (ex) {
        console.error(ex);
    }

    SetSettings(defaultSettings);
    return defaultSettings;
}

export function SetSettings(settings: Settings) {
    localStorage.setItem("Viewer_Settings", JSON.stringify(settings));
}
