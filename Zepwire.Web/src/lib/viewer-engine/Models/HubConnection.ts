/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */

import { HubConnectionState } from "../Enums/HubConnectionState";
import { IStreamResult } from "../Stream";

export type HubConnection = {
    start: () => Promise<any>;
    onclose: (callback: () => any) => any;
    state: HubConnectionState;
    invoke<T = void>(...rest): Promise<T>;
    send(...rest): Promise<void>;
    stop(): Promise<void>;
    stream<T = any>(methodName: string, ...args: any[]): IStreamResult<T>;
}

