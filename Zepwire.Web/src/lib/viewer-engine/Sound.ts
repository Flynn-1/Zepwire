/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-unused-vars */


export const Sound = new class {
    private _context: AudioContext;
    private _fileReader: FileReader = new FileReader();

    Init() {
        if (this._context) {
            // Already initialized.
            return;
        }

        if (AudioContext) {
            this._context = new AudioContext();
        }
        else if (window["webkitAudioContext"]) {
            this._context = new window["webkitAudioContext"];
        }
    }

    async Play(buffer: Uint8Array) {
        if (!this._context) {
            return;
        }

        const audioBuffer = await this.GetAudioBuffer(buffer);

        const bufferSource = this._context.createBufferSource();
        bufferSource.buffer = audioBuffer;
        bufferSource.connect(this._context.destination);
        bufferSource.start();
    };

    private GetAudioBuffer(buffer: Uint8Array): Promise<AudioBuffer> {
        return new Promise<AudioBuffer>((resolve, reject) => {
            try {
                const fr = new FileReader();
                fr.onload = async (ev) => {
                    try {
                        const audioBuffer = await this._context.decodeAudioData(fr.result as ArrayBuffer);
                        resolve(audioBuffer);
                    }
                    catch (ex) {
                        reject(ex);
                    }
                }
                fr.readAsArrayBuffer(new Blob([buffer], { 'type': 'audio/wav' }));
            }
            catch (ex) {
                reject(ex);
            }
        });
    }
}


