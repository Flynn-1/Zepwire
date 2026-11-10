#import <Foundation/Foundation.h>
#import <ScreenCaptureKit/ScreenCaptureKit.h>
#import <CoreMedia/CoreMedia.h>
#import <CoreVideo/CoreVideo.h>
#import <os/lock.h>

typedef void (*FrameCallback)(int width, int height, int bytesPerRow, const void* data);

// Reports ScreenCaptureKit failures back to managed code so it can fall back to
// CoreGraphics capture instead of waiting forever for a first frame.
// code: NSError code (or -1 for internal errors). message: UTF-8, valid only during the call.
typedef void (*ErrorCallback)(int code, const char* message);

@interface MacCapturer : NSObject <SCStreamOutput, SCStreamDelegate>
@property (nonatomic, strong) SCStream *stream;
@property (nonatomic, assign) FrameCallback callback;
@property (nonatomic, assign) ErrorCallback errorCallback;
@property (nonatomic, assign) int currentDisplayIndex;
@end

@implementation MacCapturer

- (void)reportError:(NSError *)error context:(NSString *)context {
    NSString *msg = [NSString stringWithFormat:@"%@: %@ (%@ %ld)",
                     context,
                     error.localizedDescription ?: @"unknown error",
                     error.domain ?: @"?",
                     (long)error.code];
    NSLog(@"[Zepwire] %@", msg);
    if (self.errorCallback) {
        self.errorCallback(error ? (int)error.code : -1, msg.UTF8String);
    }
}

- (void)reportMessage:(NSString *)msg {
    NSLog(@"[Zepwire] %@", msg);
    if (self.errorCallback) {
        self.errorCallback(-1, msg.UTF8String);
    }
}

- (void)startCaptureWithCallback:(FrameCallback)callback errorCallback:(ErrorCallback)errorCallback displayIndex:(int)displayIndex {
    self.callback = callback;
    self.errorCallback = errorCallback;
    self.currentDisplayIndex = displayIndex;

    // Request shareable content. This talks to the per-user replayd service, so it only
    // succeeds when the process runs inside a logged-in user's GUI session.
    [SCShareableContent getShareableContentWithCompletionHandler:^(SCShareableContent *content, NSError *error) {
        if (error || !content) {
            [self reportError:error context:@"SCShareableContent failed"];
            return;
        }

        if (content.displays.count == 0) {
            [self reportMessage:@"ScreenCaptureKit returned no displays"];
            return;
        }

        SCDisplay *display = nil;
        if (displayIndex >= 0 && displayIndex < (int)content.displays.count) {
            display = content.displays[displayIndex];
        } else {
            display = content.displays.firstObject;
        }

        if (!display) {
            [self reportMessage:@"ScreenCaptureKit target display is nil"];
            return;
        }

        SCContentFilter *filter = [[SCContentFilter alloc] initWithDisplay:display excludingApplications:@[] exceptingWindows:@[]];

        SCStreamConfiguration *config = [[SCStreamConfiguration alloc] init];
        
        // For high-DPI Retina screens (> 1920 wide), let ScreenCaptureKit's hardware GPU scaler
        // downsample the frame with 0% CPU cost. This drastically reduces per-frame memory transfer
        // and enables silky-smooth 30-60 FPS performance without CPU thermal throttling.
        int targetWidth = (int)display.width;
        int targetHeight = (int)display.height;
        if (targetWidth > 1920) {
            targetHeight = (int)((double)targetHeight * 1920.0 / targetWidth);
            targetWidth = 1920;
        }
        config.width = targetWidth;
        config.height = targetHeight;
        config.showsCursor = YES;
        config.capturesAudio = NO;
        config.minimumFrameInterval = CMTimeMake(1, 60); // Support high fluid frame rate
        config.queueDepth = 3; // Keep memory low
        config.pixelFormat = kCVPixelFormatType_32BGRA;

        self.stream = [[SCStream alloc] initWithFilter:filter configuration:config delegate:self];

        NSError *addOutputError = nil;
        dispatch_queue_t queue = dispatch_queue_create("com.zepwire.capture", DISPATCH_QUEUE_SERIAL);
        [self.stream addStreamOutput:self type:SCStreamOutputTypeScreen sampleHandlerQueue:queue error:&addOutputError];

        if (addOutputError) {
            [self reportError:addOutputError context:@"addStreamOutput failed"];
            self.stream = nil;
            return;
        }

        [self.stream startCaptureWithCompletionHandler:^(NSError *startError) {
            if (startError) {
                [self reportError:startError context:@"startCapture failed"];
                self.stream = nil;
            } else {
                NSLog(@"[Zepwire] ScreenCaptureKit stream started successfully.");
            }
        }];
    }];
}

- (void)stopCapture {
    if (self.stream) {
        [self.stream stopCaptureWithCompletionHandler:nil];
        self.stream = nil;
    }
}

// SCStreamDelegate: stream stopped unexpectedly (permission revoked, display change, etc.)
- (void)stream:(SCStream *)stream didStopWithError:(NSError *)error {
    [self reportError:error context:@"SCStream stopped"];
    self.stream = nil;
}

- (void)stream:(SCStream *)stream didOutputSampleBuffer:(CMSampleBufferRef)sampleBuffer ofType:(SCStreamOutputType)type {
    if (type != SCStreamOutputTypeScreen) return;

    CVImageBufferRef imageBuffer = CMSampleBufferGetImageBuffer(sampleBuffer);
    if (!imageBuffer) return;

    // Check if the frame has actually changed (ScreenCaptureKit provides this)
    CFArrayRef attachments = CMSampleBufferGetSampleAttachmentsArray(sampleBuffer, false);
    if (attachments) {
        CFDictionaryRef dict = (CFDictionaryRef)CFArrayGetValueAtIndex(attachments, 0);
        if (dict) {
            CFTypeRef status = CFDictionaryGetValue(dict, SCStreamFrameInfoStatus);
            if (status) {
                NSInteger statusVal = [(__bridge NSNumber *)status integerValue];
                if (statusVal == SCFrameStatusIdle) {
                    // Frame hasn't changed, no need to process
                    return;
                }
            }
        }
    }

    CVPixelBufferLockBaseAddress(imageBuffer, kCVPixelBufferLock_ReadOnly);

    void *baseAddress = CVPixelBufferGetBaseAddress(imageBuffer);
    int width = (int)CVPixelBufferGetWidth(imageBuffer);
    int height = (int)CVPixelBufferGetHeight(imageBuffer);
    int bytesPerRow = (int)CVPixelBufferGetBytesPerRow(imageBuffer);

    if (self.callback && baseAddress) {
        self.callback(width, height, bytesPerRow, baseAddress);
    }

    CVPixelBufferUnlockBaseAddress(imageBuffer, kCVPixelBufferLock_ReadOnly);
}

@end

static MacCapturer *sharedCapturer = nil;

__attribute__((visibility("default")))
void StartScreenCapture(FrameCallback callback, ErrorCallback errorCallback, int displayIndex) {
    if (!sharedCapturer) {
        sharedCapturer = [[MacCapturer alloc] init];
    }
    [sharedCapturer startCaptureWithCallback:callback errorCallback:errorCallback displayIndex:displayIndex];
}

__attribute__((visibility("default")))
void StopScreenCapture() {
    [sharedCapturer stopCapture];
}

__attribute__((visibility("default")))
bool HasScreenCapturePermission() {
    // SCShareableContent getShareableContentExcludingDesktopWindows returns empty if no permission
    // But CGPreflightScreenCaptureAccess is still the standard way to check.
    return CGPreflightScreenCaptureAccess();
}
