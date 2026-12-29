import AVFoundation
import CoreGraphics
import CoreMedia
import CoreVideo
import Foundation

struct ClipMeta: Decodable {
    let width: Int
    let height: Int
    let fps: Int32
    let flipY: Int
    let frameTimesFile: String?
    let audioEventsFile: String?
}

struct AudioEvent: Decodable {
    let timeSec: Double
    let clip: String
    let volume: Double
}

struct WavData {
    let sampleRate: Int
    let channels: Int
    let samples: [Float] // Interleaved normalized [-1, 1]
}

struct VideoEncodeResult {
    let outputFrames: Int64
    let sourceFrames: Int
    let maxFrameDeltaMs: Double
    let resampled: Bool
}

func readUInt16LE(_ data: Data, at offset: Int) -> UInt16 {
    let b0 = UInt16(data[offset])
    let b1 = UInt16(data[offset + 1]) << 8
    return b0 | b1
}

func readUInt32LE(_ data: Data, at offset: Int) -> UInt32 {
    let b0 = UInt32(data[offset])
    let b1 = UInt32(data[offset + 1]) << 8
    let b2 = UInt32(data[offset + 2]) << 16
    let b3 = UInt32(data[offset + 3]) << 24
    return b0 | b1 | b2 | b3
}

func loadWavFile(at url: URL) -> WavData? {
    guard let data = try? Data(contentsOf: url), data.count >= 44 else { return nil }
    guard String(data: data.subdata(in: 0..<4), encoding: .ascii) == "RIFF",
          String(data: data.subdata(in: 8..<12), encoding: .ascii) == "WAVE" else {
        return nil
    }

    var offset = 12
    var audioFormat: UInt16 = 0
    var numChannels: Int = 1
    var sampleRate: Int = 22050
    var bitsPerSample: UInt16 = 16
    var pcmRange: Range<Int>?

    while offset + 8 <= data.count {
        let chunkId = String(data: data.subdata(in: offset..<(offset + 4)), encoding: .ascii) ?? ""
        let chunkSize = Int(readUInt32LE(data, at: offset + 4))
        let payloadStart = offset + 8
        let payloadEnd = min(data.count, payloadStart + chunkSize)

        if chunkId == "fmt " && payloadEnd - payloadStart >= 16 {
            audioFormat = readUInt16LE(data, at: payloadStart)
            numChannels = Int(readUInt16LE(data, at: payloadStart + 2))
            sampleRate = Int(readUInt32LE(data, at: payloadStart + 4))
            bitsPerSample = readUInt16LE(data, at: payloadStart + 14)
        } else if chunkId == "data" {
            pcmRange = payloadStart..<payloadEnd
        }

        let padded = chunkSize + (chunkSize & 1)
        offset = payloadStart + padded
    }

    guard audioFormat == 1, bitsPerSample == 16, numChannels >= 1, sampleRate > 0, let range = pcmRange else {
        return nil
    }

    let sampleCount = (range.upperBound - range.lowerBound) / 2
    var floats = [Float](repeating: 0, count: sampleCount)
    data.withUnsafeBytes { raw in
        let base = raw.baseAddress!.advanced(by: range.lowerBound).assumingMemoryBound(to: UInt8.self)
        for i in 0..<sampleCount {
            let lo = UInt16(base[i * 2])
            let hi = UInt16(base[i * 2 + 1]) << 8
            let signed = Int16(bitPattern: lo | hi)
            floats[i] = Float(signed) / 32768.0
        }
    }
    return WavData(sampleRate: sampleRate, channels: numChannels, samples: floats)
}

func writeStereoWav16(left: [Float], right: [Float], sampleRate: Int, to url: URL) throws {
    let frameCount = min(left.count, right.count)
    let channels: UInt16 = 2
    let bitsPerSample: UInt16 = 16
    let byteRate = UInt32(sampleRate * Int(channels) * Int(bitsPerSample / 8))
    let blockAlign = UInt16(channels * (bitsPerSample / 8))
    let dataSize = UInt32(frameCount * Int(blockAlign))
    let riffSize = UInt32(36) + dataSize

    var out = Data(capacity: 44 + Int(dataSize))
    func appendASCII(_ s: String) { out.append(contentsOf: s.utf8) }
    func appendU16(_ v: UInt16) { var le = v.littleEndian; withUnsafeBytes(of: &le) { out.append(contentsOf: $0) } }
    func appendU32(_ v: UInt32) { var le = v.littleEndian; withUnsafeBytes(of: &le) { out.append(contentsOf: $0) } }

    appendASCII("RIFF")
    appendU32(riffSize)
    appendASCII("WAVE")
    appendASCII("fmt ")
    appendU32(16)
    appendU16(1) // PCM
    appendU16(channels)
    appendU32(UInt32(sampleRate))
    appendU32(byteRate)
    appendU16(blockAlign)
    appendU16(bitsPerSample)
    appendASCII("data")
    appendU32(dataSize)

    var pcmBytes = [UInt8](repeating: 0, count: Int(dataSize))
    for i in 0..<frameCount {
        let lVal = Int16(max(-32767.0, min(32767.0, Double(tanh(left[i])) * 32767.0)))
        let rVal = Int16(max(-32767.0, min(32767.0, Double(tanh(right[i])) * 32767.0)))
        let lBits = UInt16(bitPattern: lVal)
        let rBits = UInt16(bitPattern: rVal)
        let off = i * 4
        pcmBytes[off] = UInt8(lBits & 0xFF)
        pcmBytes[off + 1] = UInt8((lBits >> 8) & 0xFF)
        pcmBytes[off + 2] = UInt8(rBits & 0xFF)
        pcmBytes[off + 3] = UInt8((rBits >> 8) & 0xFF)
    }
    out.append(contentsOf: pcmBytes)
    try out.write(to: url)
}

func synthesizeAudioMix(eventsPath: String, wavsDir: String, durationSeconds: Double, outWavURL: URL) throws -> Int {
    let targetSampleRate = 44100
    let totalFrames = max(4410, Int(ceil(durationSeconds * Double(targetSampleRate))))
    var mixL = [Float](repeating: 0, count: totalFrames)
    var mixR = [Float](repeating: 0, count: totalFrames)

    let eventsData = try Data(contentsOf: URL(fileURLWithPath: eventsPath))
    let events = try JSONDecoder().decode([AudioEvent].self, from: eventsData)
    let wavsURL = URL(fileURLWithPath: wavsDir, isDirectory: true)
    var cache = [String: WavData]()
    var mixedCount = 0

    for ev in events {
        let clipFile = ev.clip.hasSuffix(".wav") ? ev.clip : (ev.clip + ".wav")
        let wav: WavData
        if let cached = cache[clipFile] {
            wav = cached
        } else {
            guard let loaded = loadWavFile(at: wavsURL.appendingPathComponent(clipFile)) else {
                fputs("Warning: WAV clip not found or invalid: \(clipFile)\n", stderr)
                continue
            }
            cache[clipFile] = loaded
            wav = loaded
        }

        let srcFrames = wav.samples.count / wav.channels
        guard srcFrames > 0 else { continue }
        let startOut = Int(round(max(0.0, ev.timeSec) * Double(targetSampleRate)))
        if startOut >= totalFrames { continue }

        let ratio = Double(wav.sampleRate) / Double(targetSampleRate)
        let outLen = Int(floor(Double(srcFrames) / ratio))
        let vol = Float(max(0.0, min(2.0, ev.volume)))

        for j in 0..<outLen {
            let dstIdx = startOut + j
            if dstIdx >= totalFrames { break }
            let srcPos = Double(j) * ratio
            let i0 = min(srcFrames - 1, Int(srcPos))
            let i1 = min(srcFrames - 1, i0 + 1)
            let frac = Float(srcPos - Double(i0))

            if wav.channels == 1 {
                let s = wav.samples[i0] * (1.0 - frac) + wav.samples[i1] * frac
                let scaled = s * vol
                mixL[dstIdx] += scaled
                mixR[dstIdx] += scaled
            } else {
                let l0 = wav.samples[i0 * wav.channels]
                let r0 = wav.samples[i0 * wav.channels + 1]
                let l1 = wav.samples[i1 * wav.channels]
                let r1 = wav.samples[i1 * wav.channels + 1]
                mixL[dstIdx] += (l0 * (1.0 - frac) + l1 * frac) * vol
                mixR[dstIdx] += (r0 * (1.0 - frac) + r1 * frac) * vol
            }
        }
        mixedCount += 1
    }

    try writeStereoWav16(left: mixL, right: mixR, sampleRate: targetSampleRate, to: outWavURL)
    return mixedCount
}

func appendRgbaFrame(
    chunk: Data,
    width: Int,
    height: Int,
    flipY: Bool,
    pool: CVPixelBufferPool,
    writer: AVAssetWriter,
    writerInput: AVAssetWriterInput,
    adaptor: AVAssetWriterInputPixelBufferAdaptor,
    pts: CMTime,
    outFrameIndex: Int64
) throws {
    while !writerInput.isReadyForMoreMediaData {
        Thread.sleep(forTimeInterval: 0.002)
    }

    var pixelBufferOpt: CVPixelBuffer?
    let status = CVPixelBufferPoolCreatePixelBuffer(kCFAllocatorDefault, pool, &pixelBufferOpt)
    guard status == kCVReturnSuccess, let pixelBuffer = pixelBufferOpt else {
        throw NSError(domain: "encode_mp4", code: 4, userInfo: [NSLocalizedDescriptionKey: "Failed to allocate CVPixelBuffer (status=\(status))"])
    }

    let rowBytesSrc = width * 4
    CVPixelBufferLockBaseAddress(pixelBuffer, [])
    guard let dstBase = CVPixelBufferGetBaseAddress(pixelBuffer)?.assumingMemoryBound(to: UInt8.self) else {
        CVPixelBufferUnlockBaseAddress(pixelBuffer, [])
        throw NSError(domain: "encode_mp4", code: 5, userInfo: [NSLocalizedDescriptionKey: "Pixel buffer base address is nil"])
    }
    let dstStride = CVPixelBufferGetBytesPerRow(pixelBuffer)

    chunk.withUnsafeBytes { rawBuf in
        guard let srcBase = rawBuf.bindMemory(to: UInt8.self).baseAddress else { return }
        for y in 0..<height {
            let srcY = flipY ? (height - 1 - y) : y
            let srcRow = srcBase.advanced(by: srcY * rowBytesSrc)
            let dstRow = dstBase.advanced(by: y * dstStride)
            var x = 0
            while x < width {
                let off = x * 4
                dstRow[off] = srcRow[off + 2]     // B
                dstRow[off + 1] = srcRow[off + 1] // G
                dstRow[off + 2] = srcRow[off]     // R
                dstRow[off + 3] = 255             // A
                x += 1
            }
        }
    }
    CVPixelBufferUnlockBaseAddress(pixelBuffer, [])

    if !adaptor.append(pixelBuffer, withPresentationTime: pts) {
        throw NSError(domain: "encode_mp4", code: 6, userInfo: [NSLocalizedDescriptionKey: "Failed to append frame \(outFrameIndex): \(writer.error?.localizedDescription ?? "unknown")"])
    }
}

func encodeVideoTrack(
    inputURL: URL,
    width: Int,
    height: Int,
    fps: Int32,
    flipY: Bool,
    totalFrames: Int,
    frameTimes: [Double]?,
    outputURL: URL
) throws -> VideoEncodeResult {
    try? FileManager.default.removeItem(at: outputURL)
    let writer = try AVAssetWriter(outputURL: outputURL, fileType: .mp4)
    let videoSettings: [String: Any] = [
        AVVideoCodecKey: AVVideoCodecType.h264,
        AVVideoWidthKey: width,
        AVVideoHeightKey: height,
        AVVideoCompressionPropertiesKey: [
            AVVideoAverageBitRateKey: 8_000_000,
            AVVideoExpectedSourceFrameRateKey: Int(fps),
            AVVideoMaxKeyFrameIntervalKey: Int(fps)
        ]
    ]

    let writerInput = AVAssetWriterInput(mediaType: .video, outputSettings: videoSettings)
    writerInput.expectsMediaDataInRealTime = false

    let pixelAttrs: [String: Any] = [
        kCVPixelBufferPixelFormatTypeKey as String: Int(kCVPixelFormatType_32BGRA),
        kCVPixelBufferWidthKey as String: width,
        kCVPixelBufferHeightKey as String: height,
        kCVPixelBufferBytesPerRowAlignmentKey as String: 64
    ]

    let adaptor = AVAssetWriterInputPixelBufferAdaptor(
        assetWriterInput: writerInput,
        sourcePixelBufferAttributes: pixelAttrs
    )

    guard writer.canAdd(writerInput) else {
        throw NSError(domain: "encode_mp4", code: 1, userInfo: [NSLocalizedDescriptionKey: "AVAssetWriter cannot add video input"])
    }
    writer.add(writerInput)

    guard writer.startWriting() else {
        throw NSError(domain: "encode_mp4", code: 2, userInfo: [NSLocalizedDescriptionKey: writer.error?.localizedDescription ?? "Failed to start writing"])
    }
    writer.startSession(atSourceTime: .zero)

    let handle = try FileHandle(forReadingFrom: inputURL)
    defer { try? handle.close() }

    guard let pool = adaptor.pixelBufferPool else {
        throw NSError(domain: "encode_mp4", code: 3, userInfo: [NSLocalizedDescriptionKey: "Pixel buffer pool unavailable"])
    }

    let frameBytes = width * height * 4
    var outFrames: Int64 = 0
    var maxDeltaMs = 0.0
    var usedResampling = false

    if let times = frameTimes, !times.isEmpty {
        usedResampling = true
        let usable = min(totalFrames, times.count)
        let lastFrameDur: Double
        if usable >= 2 {
            let diff = max(0.0, times[usable - 1] - times[usable - 2])
            lastFrameDur = max(1.0 / Double(fps), min(0.10, diff))
        } else {
            lastFrameDur = 1.0 / Double(fps)
        }
        let totalDuration = max(1.0 / Double(fps), times[usable - 1] + lastFrameDur)
        let outCount = max(1, Int(round(totalDuration * Double(fps))))

        var srcIdx = 0
        var cachedIdx = -1
        var cachedChunk = Data()

        for k in 0..<outCount {
            let targetT = Double(k) / Double(fps)
            while srcIdx + 1 < usable && abs(times[srcIdx + 1] - targetT) <= abs(times[srcIdx] - targetT) {
                srcIdx += 1
            }

            let deltaMs = abs(times[srcIdx] - targetT) * 1000.0
            if deltaMs > maxDeltaMs { maxDeltaMs = deltaMs }

            if srcIdx != cachedIdx {
                try handle.seek(toOffset: UInt64(srcIdx) * UInt64(frameBytes))
                let chunk = try handle.read(upToCount: frameBytes) ?? Data()
                if chunk.count < frameBytes { break }
                cachedChunk = chunk
                cachedIdx = srcIdx
            }

            let pts = CMTime(value: Int64(k), timescale: fps)
            try appendRgbaFrame(
                chunk: cachedChunk, width: width, height: height, flipY: flipY,
                pool: pool, writer: writer, writerInput: writerInput, adaptor: adaptor,
                pts: pts, outFrameIndex: Int64(k))
            outFrames += 1
        }
    } else {
        while outFrames < Int64(totalFrames) {
            let chunk = try handle.read(upToCount: frameBytes) ?? Data()
            if chunk.count < frameBytes { break }
            let pts = CMTime(value: outFrames, timescale: fps)
            try appendRgbaFrame(
                chunk: chunk, width: width, height: height, flipY: flipY,
                pool: pool, writer: writer, writerInput: writerInput, adaptor: adaptor,
                pts: pts, outFrameIndex: outFrames)
            outFrames += 1
        }
    }

    writerInput.markAsFinished()
    let sem = DispatchSemaphore(value: 0)
    writer.finishWriting { sem.signal() }
    sem.wait()

    if writer.status != .completed {
        throw NSError(domain: "encode_mp4", code: 7, userInfo: [NSLocalizedDescriptionKey: "AVAssetWriter status \(writer.status.rawValue): \(writer.error?.localizedDescription ?? "unknown")"])
    }
    return VideoEncodeResult(outputFrames: outFrames, sourceFrames: totalFrames, maxFrameDeltaMs: maxDeltaMs, resampled: usedResampling)
}

func runExport(_ session: AVAssetExportSession, outputURL: URL, fileType: AVFileType) throws {
    try? FileManager.default.removeItem(at: outputURL)
    let sem = DispatchSemaphore(value: 0)
    var exportError: Error?
    Task {
        do {
            try await session.export(to: outputURL, as: fileType)
        } catch {
            exportError = error
        }
        sem.signal()
    }
    sem.wait()
    if let err = exportError {
        throw err
    }
}

func muxVideoAndWav(videoURL: URL, wavURL: URL, outputURL: URL) throws -> (Double, Double) {
    let tempAacURL = outputURL.deletingLastPathComponent()
        .appendingPathComponent(".\(UUID().uuidString)_audio.m4a")
    defer { try? FileManager.default.removeItem(at: tempAacURL) }

    // Step 1: Convert mixed 44.1kHz stereo WAV to AAC (.m4a).
    let wavAsset = AVURLAsset(url: wavURL)
    guard let aacSession = AVAssetExportSession(asset: wavAsset, presetName: AVAssetExportPresetAppleM4A) else {
        throw NSError(domain: "encode_mp4", code: 10, userInfo: [NSLocalizedDescriptionKey: "Cannot create AAC export session"])
    }
    try runExport(aacSession, outputURL: tempAacURL, fileType: .m4a)

    // Step 2: Passthrough-mux H.264 video + AAC audio into final MP4 without re-encoding video.
    let videoAsset = AVURLAsset(url: videoURL)
    let audioAsset = AVURLAsset(url: tempAacURL)
    let composition = AVMutableComposition()

    let loadSem = DispatchSemaphore(value: 0)
    var loadError: Error?
    var videoTrackSrc: AVAssetTrack?
    var audioTrackSrc: AVAssetTrack?
    var videoDuration: CMTime = .zero
    var audioDuration: CMTime = .zero

    Task {
        do {
            videoTrackSrc = try await videoAsset.loadTracks(withMediaType: .video).first
            audioTrackSrc = try await audioAsset.loadTracks(withMediaType: .audio).first
            videoDuration = try await videoAsset.load(.duration)
            audioDuration = try await audioAsset.load(.duration)
        } catch {
            loadError = error
        }
        loadSem.signal()
    }
    loadSem.wait()
    if let err = loadError { throw err }

    guard let vSrc = videoTrackSrc,
          let aSrc = audioTrackSrc,
          let compVideo = composition.addMutableTrack(withMediaType: .video, preferredTrackID: kCMPersistentTrackID_Invalid),
          let compAudio = composition.addMutableTrack(withMediaType: .audio, preferredTrackID: kCMPersistentTrackID_Invalid) else {
        throw NSError(domain: "encode_mp4", code: 11, userInfo: [NSLocalizedDescriptionKey: "Missing video/audio tracks for muxing"])
    }

    try compVideo.insertTimeRange(CMTimeRange(start: .zero, duration: videoDuration), of: vSrc, at: .zero)
    let clampedAudioDuration = CMTimeMinimum(videoDuration, audioDuration)
    try compAudio.insertTimeRange(CMTimeRange(start: .zero, duration: clampedAudioDuration), of: aSrc, at: .zero)

    guard let muxSession = AVAssetExportSession(asset: composition, presetName: AVAssetExportPresetPassthrough) else {
        throw NSError(domain: "encode_mp4", code: 12, userInfo: [NSLocalizedDescriptionKey: "Cannot create passthrough MP4 mux session"])
    }
    muxSession.shouldOptimizeForNetworkUse = true
    try runExport(muxSession, outputURL: outputURL, fileType: .mp4)
    return (CMTimeGetSeconds(videoDuration), CMTimeGetSeconds(clampedAudioDuration))
}

func loadFrameTimesIfPresent(explicitPath: String?, rgbaPath: String) -> [Double]? {
    let candidate: String
    if let explicit = explicitPath, FileManager.default.fileExists(atPath: explicit) {
        candidate = explicit
    } else {
        let base = rgbaPath.hasSuffix(".rgba") ? String(rgbaPath.dropLast(5)) : rgbaPath
        let sibling = base + ".frame_times.json"
        if FileManager.default.fileExists(atPath: sibling) {
            candidate = sibling
        } else {
            return nil
        }
    }

    guard let data = try? Data(contentsOf: URL(fileURLWithPath: candidate)),
          let times = try? JSONDecoder().decode([Double].self, from: data),
          !times.isEmpty else {
        return nil
    }
    return times
}

// --- Entrypoint ---
let inputPath: String
let width: Int
let height: Int
let fps: Int32
let flipY: Bool
let outputPath: String
var frameTimesPath: String? = nil
var audioEventsPath: String? = nil
var wavsDirPath: String? = nil

if CommandLine.arguments.count >= 4 && CommandLine.arguments[1] == "--from-meta" {
    let metaURL = URL(fileURLWithPath: CommandLine.arguments[2])
    let metaData = try Data(contentsOf: metaURL)
    let meta = try JSONDecoder().decode(ClipMeta.self, from: metaData)
    let metaDir = metaURL.deletingLastPathComponent()
    let baseName = metaURL.lastPathComponent.replacingOccurrences(of: ".meta.json", with: "")
    inputPath = metaDir.appendingPathComponent(baseName + ".rgba").path
    width = meta.width
    height = meta.height
    fps = meta.fps
    flipY = meta.flipY == 1
    outputPath = CommandLine.arguments[3]
    if let ftFile = meta.frameTimesFile {
        let candidate = metaDir.appendingPathComponent(ftFile).path
        if FileManager.default.fileExists(atPath: candidate) { frameTimesPath = candidate }
    }
    let wavsCandidate = CommandLine.arguments.count >= 5
        ? CommandLine.arguments[4]
        : metaDir.appendingPathComponent("wavs").path
    if let audioFile = meta.audioEventsFile {
        let eventsCandidate = metaDir.appendingPathComponent(audioFile).path
        if FileManager.default.fileExists(atPath: eventsCandidate) && FileManager.default.fileExists(atPath: wavsCandidate) {
            audioEventsPath = eventsCandidate
            wavsDirPath = wavsCandidate
        }
    }
} else if CommandLine.arguments.count == 7 || CommandLine.arguments.count == 9 {
    inputPath = CommandLine.arguments[1]
    guard let w = Int(CommandLine.arguments[2]), w > 0,
          let h = Int(CommandLine.arguments[3]), h > 0,
          let f = Int32(CommandLine.arguments[4]), f > 0,
          let flipFlag = Int(CommandLine.arguments[5]), (flipFlag == 0 || flipFlag == 1) else {
        fputs("Invalid numeric arguments.\n", stderr)
        exit(2)
    }
    width = w
    height = h
    fps = f
    flipY = flipFlag == 1
    outputPath = CommandLine.arguments[6]
    if CommandLine.arguments.count == 9 {
        audioEventsPath = CommandLine.arguments[7]
        wavsDirPath = CommandLine.arguments[8]
    }
} else {
    fputs("Usage:\n", stderr)
    fputs("  encode_mp4 <input.rgba> <width> <height> <fps> <flip_y:0|1> <output.mp4> [audio_events.json wavs_dir]\n", stderr)
    fputs("  encode_mp4 --from-meta <clip.meta.json> <output.mp4> [wavs_dir]\n", stderr)
    exit(2)
}

let hasAudio = audioEventsPath != nil && wavsDirPath != nil
let inputURL = URL(fileURLWithPath: inputPath)
let outputURL = URL(fileURLWithPath: outputPath)
let frameBytes = width * height * 4

guard FileManager.default.fileExists(atPath: inputPath) else {
    fputs("Input file does not exist: \(inputPath)\n", stderr)
    exit(2)
}

let attrs = try FileManager.default.attributesOfItem(atPath: inputPath)
let fileSize = (attrs[.size] as? NSNumber)?.intValue ?? 0
let totalFrames = fileSize / frameBytes
guard totalFrames > 0 else {
    fputs("Input file contains 0 complete frames (size=\(fileSize), frameBytes=\(frameBytes)).\n", stderr)
    exit(2)
}

let frameTimes = loadFrameTimesIfPresent(explicitPath: frameTimesPath, rgbaPath: inputPath)
try FileManager.default.createDirectory(at: outputURL.deletingLastPathComponent(), withIntermediateDirectories: true)

if hasAudio, let eventsPath = audioEventsPath, let wavsDir = wavsDirPath {
    let uid = UUID().uuidString
    let dir = outputURL.deletingLastPathComponent()
    let tempVideoURL = dir.appendingPathComponent(".\(uid)_video.mp4")
    let tempWavURL = dir.appendingPathComponent(".\(uid)_mix.wav")
    defer {
        try? FileManager.default.removeItem(at: tempVideoURL)
        try? FileManager.default.removeItem(at: tempWavURL)
    }

    let vidRes = try encodeVideoTrack(
        inputURL: inputURL, width: width, height: height, fps: fps, flipY: flipY,
        totalFrames: totalFrames, frameTimes: frameTimes, outputURL: tempVideoURL)
    let duration = Double(vidRes.outputFrames) / Double(fps)
    let mixedEvents = try synthesizeAudioMix(
        eventsPath: eventsPath, wavsDir: wavsDir, durationSeconds: duration, outWavURL: tempWavURL)
    let (vDur, aDur) = try muxVideoAndWav(videoURL: tempVideoURL, wavURL: tempWavURL, outputURL: outputURL)

    let outAttrs = try FileManager.default.attributesOfItem(atPath: outputPath)
    let outBytes = (outAttrs[.size] as? NSNumber)?.intValue ?? 0
    let syncTag = vidRes.resampled
        ? String(format: "timestamp-synced (src=%d, maxFrameDeltaMs=%.2f)", vidRes.sourceFrames, vidRes.maxFrameDeltaMs)
        : "sequential"
    print(String(format: "Encoded %@: %lld frames, %dx%d @ %dfps (video=%.3fs, audio=%.3fs), %@, %d audio cues muxed (AAC 44.1kHz stereo), %d bytes",
                 outputPath, vidRes.outputFrames, width, height, fps, vDur, aDur, syncTag, mixedEvents, outBytes))
} else {
    let vidRes = try encodeVideoTrack(
        inputURL: inputURL, width: width, height: height, fps: fps, flipY: flipY,
        totalFrames: totalFrames, frameTimes: frameTimes, outputURL: outputURL)
    let outAttrs = try FileManager.default.attributesOfItem(atPath: outputPath)
    let outBytes = (outAttrs[.size] as? NSNumber)?.intValue ?? 0
    let duration = Double(vidRes.outputFrames) / Double(fps)
    let syncTag = vidRes.resampled
        ? String(format: "timestamp-synced (src=%d, maxFrameDeltaMs=%.2f)", vidRes.sourceFrames, vidRes.maxFrameDeltaMs)
        : "sequential"
    print(String(format: "Encoded %@: %lld frames, %dx%d @ %dfps (%.3fs), %@, video-only, %d bytes",
                 outputPath, vidRes.outputFrames, width, height, fps, duration, syncTag, outBytes))
}
