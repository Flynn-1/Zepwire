import { ClipboardWatcher } from "./ClipboardWatcher";
import { DtoMessageHandler } from "./DtoMessageHandler";
import { ApplyInputHandlers } from "./InputEventHandlers";
import { MessageSender } from "./MessageSender";
import { SessionRecorder } from "./SessionRecorder";
import { ViewerHubConnection } from "./ViewerHubConnection";
import { RemoteControlMode } from "./Enums/RemoteControlMode";
import { ParseSearchString } from "./Utilities";
import { scrubSensitiveUrlParams } from "../urlSecurity";

export class ViewerApp {
    static Mode: RemoteControlMode = RemoteControlMode.Unknown;
    static SessionId: string = "";
    static AccessKey: string = "";
    static RequesterName: string = "";
    static ViewOnlyMode: boolean = false;
    static ClipboardWatcher: ClipboardWatcher;
    static DtoMessageHandler: DtoMessageHandler;
    static MessageSender: MessageSender;
    static SessionRecorder: SessionRecorder;
    static ViewerHubConnection: ViewerHubConnection;

    static Init() {
        const queryString = ParseSearchString();
        const mode = queryString["mode"];

        this.Mode = mode === "Unattended"
            ? RemoteControlMode.Unattended
            : RemoteControlMode.Attended;

        this.SessionId = queryString["sessionId"] || "";
        this.AccessKey = queryString["accessKey"] || "";
        this.RequesterName = queryString["requesterName"] || "";
        this.ViewOnlyMode = (queryString["viewOnly"] ?? queryString["viewonly"]) === "true";

        scrubSensitiveUrlParams(["accessKey", "otp"]);

        this.ClipboardWatcher = new ClipboardWatcher();
        this.DtoMessageHandler = new DtoMessageHandler();
        this.MessageSender = new MessageSender();
        this.SessionRecorder = new SessionRecorder();
        this.ViewerHubConnection = new ViewerHubConnection();
        (window as unknown as { ViewerApp: typeof ViewerApp }).ViewerApp = ViewerApp;

        ApplyInputHandlers();

        if (this.Mode === RemoteControlMode.Unattended) {
            this.ConnectToClient();
        }
    }

    static ConnectToClient() {
        const nameInput = document.getElementById("nameInput") as HTMLInputElement;
        if (nameInput) {
            this.RequesterName = nameInput.value;
        }
        this.ViewerHubConnection.Connect();
    }
}