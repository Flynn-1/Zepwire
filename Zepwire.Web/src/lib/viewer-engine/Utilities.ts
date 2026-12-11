import { parseViewerParams } from "../urlSecurity";
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

/**
 * Splits a string into "parts" number of pieces.  Once "parts" number is
 * reached, additional occurrences of the splitter are ignored.
 * @param splitter
 * @param parts
 */
export function Split(originalString:string, splitter: string, parts: number):Array<string> {
    const returnArray = [];
    let remainingString = originalString;
    for (let i = 1; i < parts; i++) {
        if (remainingString.indexOf(splitter) == -1) {
            break;
        }
        returnArray.push(remainingString.slice(0, remainingString.indexOf(splitter)));
        remainingString = remainingString.slice(remainingString.indexOf(splitter) + splitter.length);
    }
    returnArray.push(remainingString);
    return returnArray;
}

export function CreateGUID() {
    if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
        return crypto.randomUUID();
    }
    const bytes = new Uint8Array(16);
    crypto.getRandomValues(bytes);
    bytes[6] = (bytes[6] & 0x0f) | 0x40;
    bytes[8] = (bytes[8] & 0x3f) | 0x80;
    const hex = Array.from(bytes, b => b.toString(16).padStart(2, "0")).join("");
    return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

export function EncodeForHTML(text: string) {
    const tempDiv = document.createElement("div");
    tempDiv.innerText = text;
    return tempDiv.innerHTML;
}

export function ParseSearchString() {
    return parseViewerParams(location.search, location.hash);
}

export function GetDistanceBetween(fromX: number, fromY: number, toX: number, toY: number) {
    return Math.sqrt(Math.pow(fromX - toX, 2) +
        Math.pow(fromY - toY, 2));
}

export function GetUint64(dataview: DataView, byteOffset: number, littleEndian: boolean) {
    // split 64-bit number into two 32-bit (4-byte) parts
    const left = dataview.getUint32(byteOffset, littleEndian);
    const right = dataview.getUint32(byteOffset + 4, littleEndian);

    // combine the two 32-bit values
    const combined = littleEndian
        ? left + 2 ** 32 * right
        : 2 ** 32 * left + right;

    if (!Number.isSafeInteger(combined))
        console.warn(combined, "exceeds MAX_SAFE_INTEGER. Precision may be lost");

    return combined;
}

export async function When(predicate: () => boolean, pollingTimeMs: number = 100) {
    return new Promise<void>((resolve, reject) => {
        function checkCondition() {
            if (predicate()) {
                resolve();
            }
            else {
                window.setTimeout(() => {
                    checkCondition();
                }, pollingTimeMs);
            }
        }
        checkCondition();
    })
}

// Useful for testing.
export async function WaitFor(waitMilliseconds: number) : Promise<void> {
    return new Promise<void>((resolve) => {
        window.setTimeout(() => {
            resolve();
        }, waitMilliseconds);
    })
}

export function ConvertBase64ToUInt8Array(base64:string) {
    const binaryString = window.atob(base64);
    const bytes = new Uint8ClampedArray(binaryString.length);
    for (let i = 0; i < binaryString.length; i++) {
        bytes[i] = binaryString.charCodeAt(i);
    }
    return bytes;
}

export function ConvertUInt8ArrayToBase64(array: Uint8Array): string {
    let base64String = '';
    for (let i = 0; i < array.byteLength; i++) {
        base64String += String.fromCharCode(array[i]);
    }
    return btoa(base64String);
}

export function FormatScriptOutput(output: string) {
    return EncodeForHTML(output).replace(/ /g, "&nbsp;").replace(/\n/g, "<br>");
}

export function FormatScriptOutputArray(output: string[]) {
    return output.map(x => EncodeForHTML(x)).join("<br>");
}

export function RemoveFromArray(array: Array<any>, item: any) {
    const index = array.indexOf(item);
    if (index > -1) {
        array.splice(index, 1);
    }
};


