#import <Foundation/Foundation.h>
#import <ScreenCaptureKit/ScreenCaptureKit.h>
#import <CoreMedia/CoreMedia.h>
#import <CoreVideo/CoreVideo.h>
#import <VideoToolbox/VideoToolbox.h>
#import <os/lock.h>

typedef void (*H264PacketCallback)(const uint8_t* data, int length, int isKeyFrame, int64_t ptsMs);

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

static VTCompressionSessionRef gH264Session = NULL;
static H264PacketCallback gH264Callback = NULL;
static int gH264Width = 0;
static int gH264Height = 0;
static os_unfair_lock gH264Lock = OS_UNFAIR_LOCK_INIT;

static const uint8_t kAnnexBStartCode[4] = { 0x00, 0x00, 0x00, 0x01 };

static void H264OutputCallback(
    void *outputCallbackRefCon,
    void *sourceFrameRefCon,
    OSStatus status,
    VTEncodeInfoFlags infoFlags,
    CMSampleBufferRef sampleBuffer)
{
    if (status != noErr || !sampleBuffer || !CMSampleBufferDataIsReady(sampleBuffer)) {
        return;
    }

    H264PacketCallback cb = gH264Callback;
    if (!cb) return;

    bool isKeyFrame = false;
    CFArrayRef attachments = CMSampleBufferGetSampleAttachmentsArray(sampleBuffer, false);
    if (attachments && CFArrayGetCount(attachments) > 0) {
        CFDictionaryRef dict = (CFDictionaryRef)CFArrayGetValueAtIndex(attachments, 0);
        if (dict) {
            CFBooleanRef notSync = (CFBooleanRef)CFDictionaryGetValue(dict, kCMSampleAttachmentKey_NotSync);
            isKeyFrame = (notSync == NULL || !CFBooleanGetValue(notSync));
        }
    } else {
        isKeyFrame = true;
    }

    NSMutableData *packet = [[NSMutableData alloc] initWithCapacity:65536];

    if (isKeyFrame) {
        CMFormatDescriptionRef format = CMSampleBufferGetFormatDescription(sampleBuffer);
        if (format) {
            size_t paramCount = 0;
            CMVideoFormatDescriptionGetH264ParameterSetAtIndex(format, 0, NULL, NULL, &paramCount, NULL);
            for (size_t i = 0; i < paramCount; i++) {
                const uint8_t *paramSet = NULL;
                size_t paramSize = 0;
                if (CMVideoFormatDescriptionGetH264ParameterSetAtIndex(format, i, &paramSet, &paramSize, NULL, NULL) == noErr && paramSet && paramSize > 0) {
                    [packet appendBytes:kAnnexBStartCode length:4];
                    [packet appendBytes:paramSet length:paramSize];
                }
            }
        }
    }

    CMBlockBufferRef blockBuffer = CMSampleBufferGetDataBuffer(sampleBuffer);
    if (!blockBuffer) return;

    size_t lengthAtOffset = 0;
    size_t totalLength = 0;
    char *dataPointer = NULL;
    if (CMBlockBufferGetDataPointer(blockBuffer, 0, &lengthAtOffset, &totalLength, &dataPointer) != noErr || !dataPointer) {
        return;
    }

    size_t offset = 0;
    while (offset + 4 <= totalLength) {
        uint32_t naluLength = 0;
        memcpy(&naluLength, dataPointer + offset, 4);
        naluLength = CFSwapInt32BigToHost(naluLength);
        offset += 4;
        if (offset + naluLength > totalLength) break;
        [packet appendBytes:kAnnexBStartCode length:4];
        [packet appendBytes:dataPointer + offset length:naluLength];
        offset += naluLength;
    }

    if (packet.length > 0) {
        CMTime pts = CMSampleBufferGetPresentationTimeStamp(sampleBuffer);
        int64_t ptsMs = CMTIME_IS_VALID(pts) ? (int64_t)(CMTimeGetSeconds(pts) * 1000.0) : 0;
        cb((const uint8_t *)packet.bytes, (int)packet.length, isKeyFrame ? 1 : 0, ptsMs);
    }
}

__attribute__((visibility("default")))
bool InitH264Encoder(int width, int height, int fps, int bitrateBps, H264PacketCallback callback) {
    os_unfair_lock_lock(&gH264Lock);
    if (gH264Session) {
        VTCompressionSessionInvalidate(gH264Session);
        CFRelease(gH264Session);
        gH264Session = NULL;
    }

    int evenW = (width & ~1);
    int evenH = (height & ~1);
    if (evenW < 16 || evenH < 16) {
        os_unfair_lock_unlock(&gH264Lock);
        return false;
    }

    gH264Callback = callback;
    gH264Width = evenW;
    gH264Height = evenH;

    OSStatus status = VTCompressionSessionCreate(
        kCFAllocatorDefault,
        evenW,
        evenH,
        kCMVideoCodecType_H264,
        NULL,
        NULL,
        kCFAllocatorDefault,
        H264OutputCallback,
        NULL,
        &gH264Session);

    if (status != noErr || !gH264Session) {
        gH264Session = NULL;
        os_unfair_lock_unlock(&gH264Lock);
        return false;
    }

    VTSessionSetProperty(gH264Session, kVTCompressionPropertyKey_RealTime, kCFBooleanTrue);
    VTSessionSetProperty(gH264Session, kVTCompressionPropertyKey_ProfileLevel, kVTProfileLevel_H264_Baseline_AutoLevel);
    VTSessionSetProperty(gH264Session, kVTCompressionPropertyKey_AllowFrameReordering, kCFBooleanFalse);

    int targetFps = fps > 0 ? fps : 30;
    CFNumberRef fpsNum = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &targetFps);
    VTSessionSetProperty(gH264Session, kVTCompressionPropertyKey_ExpectedFrameRate, fpsNum);
    CFRelease(fpsNum);

    int keyInterval = targetFps * 2;
    CFNumberRef keyNum = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &keyInterval);
    VTSessionSetProperty(gH264Session, kVTCompressionPropertyKey_MaxKeyFrameInterval, keyNum);
    CFRelease(keyNum);

    int targetBitrate = bitrateBps > 100000 ? bitrateBps : 2500000;
    CFNumberRef brNum = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &targetBitrate);
    VTSessionSetProperty(gH264Session, kVTCompressionPropertyKey_AverageBitRate, brNum);
    CFRelease(brNum);

    status = VTCompressionSessionPrepareToEncodeFrames(gH264Session);
    if (status != noErr) {
        VTCompressionSessionInvalidate(gH264Session);
        CFRelease(gH264Session);
        gH264Session = NULL;
        os_unfair_lock_unlock(&gH264Lock);
        return false;
    }

    os_unfair_lock_unlock(&gH264Lock);
    return true;
}

__attribute__((visibility("default")))
bool EncodeH264Frame(const void* bgra, int width, int height, int bytesPerRow, int64_t ptsMs, int forceKeyFrame) {
    if (!bgra || width <= 0 || height <= 0) return false;

    os_unfair_lock_lock(&gH264Lock);
    VTCompressionSessionRef session = gH264Session;
    int targetW = gH264Width;
    int targetH = gH264Height;
    if (!session) {
        os_unfair_lock_unlock(&gH264Lock);
        return false;
    }
    CFRetain(session);
    os_unfair_lock_unlock(&gH264Lock);

    CVPixelBufferRef pixelBuffer = NULL;
    NSDictionary *attrs = @{
        (id)kCVPixelBufferCGImageCompatibilityKey: @YES,
        (id)kCVPixelBufferCGBitmapContextCompatibilityKey: @YES,
        (id)kCVPixelBufferIOSurfacePropertiesKey: @{}
    };
    CVReturn cvStatus = CVPixelBufferCreate(
        kCFAllocatorDefault,
        targetW,
        targetH,
        kCVPixelFormatType_32BGRA,
        (__bridge CFDictionaryRef)attrs,
        &pixelBuffer);

    if (cvStatus != kCVReturnSuccess || !pixelBuffer) {
        CFRelease(session);
        return false;
    }

    CVPixelBufferLockBaseAddress(pixelBuffer, 0);
    uint8_t *dst = (uint8_t *)CVPixelBufferGetBaseAddress(pixelBuffer);
    size_t dstStride = CVPixelBufferGetBytesPerRow(pixelBuffer);
    const uint8_t *src = (const uint8_t *)bgra;
    int copyRows = height < targetH ? height : targetH;
    int copyBytes = (width < targetW ? width : targetW) * 4;
    for (int y = 0; y < copyRows; y++) {
        memcpy(dst + y * dstStride, src + y * bytesPerRow, copyBytes);
    }
    CVPixelBufferUnlockBaseAddress(pixelBuffer, 0);

    NSDictionary *frameProps = forceKeyFrame
        ? @{ (__bridge NSString *)kVTEncodeFrameOptionKey_ForceKeyFrame: @YES }
        : nil;
    CMTime pts = CMTimeMake(ptsMs, 1000);
    OSStatus encStatus = VTCompressionSessionEncodeFrame(
        session,
        pixelBuffer,
        pts,
        kCMTimeInvalid,
        (__bridge CFDictionaryRef)frameProps,
        NULL,
        NULL);
    VTCompressionSessionCompleteFrames(session, pts);

    CVPixelBufferRelease(pixelBuffer);
    CFRelease(session);
    return encStatus == noErr;
}

__attribute__((visibility("default")))
void DestroyH264Encoder(void) {
    os_unfair_lock_lock(&gH264Lock);
    if (gH264Session) {
        VTCompressionSessionInvalidate(gH264Session);
        CFRelease(gH264Session);
        gH264Session = NULL;
    }
    gH264Callback = NULL;
    gH264Width = 0;
    gH264Height = 0;
    os_unfair_lock_unlock(&gH264Lock);
}
