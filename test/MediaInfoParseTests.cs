using System;
using Xunit;

namespace FFmpegFluent.Tests
{
    /// <summary>
    /// Tests for MediaInfo.Parse method using real ffprobe JSON samples.
    /// </summary>
    public class MediaInfoParseTests
    {
        /// <summary>
        /// Sample ffprobe JSON for an MP4 file with H.264 video and AAC audio.
        /// </summary>
        private const string Mp4H264AacJson = """
            {
                "streams": [
                    {
                        "index": 0,
                        "codec_name": "h264",
                        "codec_long_name": "H.264 / AVC / MPEG-4 AVC / MPEG-4 part 10",
                        "profile": "High",
                        "codec_type": "video",
                        "codec_tag_string": "avc1",
                        "codec_tag": "0x31637661",
                        "width": 1920,
                        "height": 1080,
                        "coded_width": 1920,
                        "coded_height": 1088,
                        "closed_captions": 0,
                        "film_grain": 0,
                        "has_b_frames": 2,
                        "sample_aspect_ratio": "1:1",
                        "display_aspect_ratio": "16:9",
                        "pix_fmt": "yuv420p",
                        "level": 40,
                        "chroma_location": "left",
                        "refs": 1,
                        "is_avc": "true",
                        "nal_length_size": "4",
                        "r_frame_rate": "30000/1001",
                        "avg_frame_rate": "30000/1001",
                        "time_base": "1/30000",
                        "start_pts": 0,
                        "start_time": "0.000000",
                        "duration_ts": 300000,
                        "duration": "10.000000",
                        "bit_rate": "5000000",
                        "bits_per_raw_sample": "8",
                        "nb_frames": "300",
                        "disposition": {
                            "default": 1,
                            "dub": 0,
                            "original": 0,
                            "comment": 0,
                            "lyrics": 0,
                            "karaoke": 0,
                            "forced": 0,
                            "hearing_impaired": 0,
                            "visual_impaired": 0,
                            "clean_effects": 0,
                            "attached_pic": 0,
                            "timed_thumbnails": 0,
                            "captions": 0,
                            "descriptions": 0,
                            "metadata": 0,
                            "dependent": 0,
                            "still_image": 0
                        },
                        "tags": {
                            "language": "eng",
                            "handler_name": "VideoHandler",
                            "vendor_id": "[0][0][0][0]"
                        }
                    },
                    {
                        "index": 1,
                        "codec_name": "aac",
                        "codec_long_name": "AAC (Advanced Audio Coding)",
                        "profile": "LC",
                        "codec_type": "audio",
                        "codec_tag_string": "mp4a",
                        "codec_tag": "0x6134706d",
                        "sample_fmt": "fltp",
                        "sample_rate": "48000",
                        "channels": 2,
                        "channel_layout": "stereo",
                        "bits_per_sample": 0,
                        "r_frame_rate": "0/0",
                        "avg_frame_rate": "0/0",
                        "time_base": "1/48000",
                        "start_pts": 0,
                        "start_time": "0.000000",
                        "duration_ts": 480000,
                        "duration": "10.000000",
                        "bit_rate": "128000",
                        "nb_frames": "468",
                        "disposition": {
                            "default": 1,
                            "dub": 0,
                            "original": 0,
                            "comment": 0,
                            "lyrics": 0,
                            "karaoke": 0,
                            "forced": 0,
                            "hearing_impaired": 0,
                            "visual_impaired": 0,
                            "clean_effects": 0,
                            "attached_pic": 0,
                            "timed_thumbnails": 0,
                            "captions": 0,
                            "descriptions": 0,
                            "metadata": 0,
                            "dependent": 0,
                            "still_image": 0
                        },
                        "tags": {
                            "language": "eng",
                            "handler_name": "SoundHandler",
                            "vendor_id": "[0][0][0][0]"
                        }
                    }
                ],
                "format": {
                    "filename": "test.mp4",
                    "nb_streams": 2,
                    "nb_programs": 0,
                    "format_name": "mov,mp4,m4a,3gp,3g2,mj2",
                    "format_long_name": "QuickTime / MOV",
                    "start_time": "0.000000",
                    "duration": "10.000000",
                    "size": "6400000",
                    "bit_rate": "5128000",
                    "probe_score": 100,
                    "tags": {
                        "major_brand": "isom",
                        "minor_version": "512",
                        "compatible_brands": "isomiso2avc1mp41",
                        "encoder": "Lavf58.29.100"
                    }
                }
            }
            """;

        /// <summary>
        /// Sample ffprobe JSON for an audio-only MP3 file without bit_rate in format.
        /// </summary>
        private const string Mp3AudioOnlyJson = """
            {
                "streams": [
                    {
                        "index": 0,
                        "codec_name": "mp3",
                        "codec_long_name": "MP3 (MPEG audio layer 3)",
                        "profile": "Layer 3",
                        "codec_type": "audio",
                        "codec_tag_string": "[0][0][0][0]",
                        "codec_tag": "0x0000",
                        "sample_fmt": "s16p",
                        "sample_rate": "44100",
                        "channels": 2,
                        "channel_layout": "stereo",
                        "bits_per_sample": 0,
                        "r_frame_rate": "0/0",
                        "avg_frame_rate": "0/0",
                        "time_base": "1/14112000",
                        "start_pts": 0,
                        "start_time": "0.000000",
                        "duration_ts": 21168000,
                        "duration": "150.000000",
                        "bit_rate": "192000",
                        "nb_frames": "4320",
                        "disposition": {
                            "default": 1,
                            "dub": 0,
                            "original": 0,
                            "comment": 0,
                            "lyrics": 0,
                            "karaoke": 0,
                            "forced": 0,
                            "hearing_impaired": 0,
                            "visual_impaired": 0,
                            "clean_effects": 0,
                            "attached_pic": 0,
                            "timed_thumbnails": 0,
                            "captions": 0,
                            "descriptions": 0,
                            "metadata": 0,
                            "dependent": 0,
                            "still_image": 0
                        },
                        "tags": {
                            "title": "Test Song",
                            "artist": "Test Artist",
                            "album": "Test Album",
                            "date": "2024",
                            "genre": "Test",
                            "track": "1"
                        }
                    }
                ],
                "format": {
                    "filename": "test.mp3",
                    "nb_streams": 1,
                    "nb_programs": 0,
                    "format_name": "mp3",
                    "format_long_name": "MP2/3 (MPEG audio layer 2/3)",
                    "start_time": "0.000000",
                    "duration": "150.000000",
                    "size": "3600000",
                    "probe_score": 51
                }
            }
            """;

        /// <summary>
        /// Sample ffprobe JSON for a PNG image file (no audio, no video stream in traditional sense).
        /// </summary>
        private const string PngImageJson = """
            {
                "streams": [
                    {
                        "index": 0,
                        "codec_name": "png",
                        "codec_long_name": "PNG (Portable Network Graphics) image",
                        "codec_type": "video",
                        "codec_tag_string": "[0][0][0][0]",
                        "codec_tag": "0x0000",
                        "width": 800,
                        "height": 600,
                        "coded_width": 800,
                        "coded_height": 600,
                        "closed_captions": 0,
                        "film_grain": 0,
                        "has_b_frames": 0,
                        "pix_fmt": "rgba",
                        "level": -99,
                        "r_frame_rate": "25/1",
                        "avg_frame_rate": "25/1",
                        "time_base": "1/25",
                        "start_pts": 0,
                        "start_time": "0.000000",
                        "duration_ts": 1,
                        "duration": "0.040000",
                        "bit_rate": "N/A",
                        "nb_frames": "1",
                        "disposition": {
                            "default": 1,
                            "dub": 0,
                            "original": 0,
                            "comment": 0,
                            "lyrics": 0,
                            "karaoke": 0,
                            "forced": 0,
                            "hearing_impaired": 0,
                            "visual_impaired": 0,
                            "clean_effects": 0,
                            "attached_pic": 1,
                            "timed_thumbnails": 0,
                            "captions": 0,
                            "descriptions": 0,
                            "metadata": 0,
                            "dependent": 0,
                            "still_image": 1
                        }
                    }
                ],
                "format": {
                    "filename": "test.png",
                    "nb_streams": 1,
                    "nb_programs": 0,
                    "format_name": "image2",
                    "format_long_name": "image2 sequence",
                    "start_time": "0.000000",
                    "duration": "0.040000",
                    "size": "120000",
                    "probe_score": 50
                }
            }
            """;

        [Fact]
        public void Parse_Mp4H264Aac_ReturnsCorrectMediaInfo()
        {
            var mediaInfo = MediaInfo.Parse(Mp4H264AacJson);

            Assert.Equal(TimeSpan.FromSeconds(10), mediaInfo.Duration);
            Assert.Equal(5128000, mediaInfo.BitRate);
            Assert.Equal("h264", mediaInfo.VideoCodec);
            Assert.Equal("aac", mediaInfo.AudioCodec);
            Assert.Equal(1920, mediaInfo.Width);
            Assert.Equal(1080, mediaInfo.Height);
            Assert.Equal(30000.0 / 1001.0, mediaInfo.FrameRate, 5);
            Assert.Equal(2, mediaInfo.AudioChannels);
            Assert.Equal(48000, mediaInfo.SampleRate);
            Assert.Equal("mov,mp4,m4a,3gp,3g2,mj2", mediaInfo.FormatName);
        }

        [Fact]
        public void Parse_Mp3AudioOnly_ReturnsCorrectMediaInfo()
        {
            var mediaInfo = MediaInfo.Parse(Mp3AudioOnlyJson);

            Assert.Equal(TimeSpan.FromSeconds(150), mediaInfo.Duration);
            Assert.Equal(0, mediaInfo.BitRate); // Missing bit_rate in format
            Assert.Null(mediaInfo.VideoCodec);
            Assert.Equal("mp3", mediaInfo.AudioCodec);
            Assert.Equal(0, mediaInfo.Width);
            Assert.Equal(0, mediaInfo.Height);
            Assert.Equal(0, mediaInfo.FrameRate);
            Assert.Equal(2, mediaInfo.AudioChannels);
            Assert.Equal(44100, mediaInfo.SampleRate);
            Assert.Equal("mp3", mediaInfo.FormatName);
        }

        [Fact]
        public void Parse_PngImage_ReturnsCorrectMediaInfo()
        {
            var mediaInfo = MediaInfo.Parse(PngImageJson);

            Assert.Equal(TimeSpan.FromSeconds(0.04), mediaInfo.Duration);
            Assert.Equal(0, mediaInfo.BitRate); // Missing bit_rate in format
            Assert.Equal("png", mediaInfo.VideoCodec);
            Assert.Null(mediaInfo.AudioCodec);
            Assert.Equal(800, mediaInfo.Width);
            Assert.Equal(600, mediaInfo.Height);
            Assert.Equal(25.0, mediaInfo.FrameRate);
            Assert.Equal(0, mediaInfo.AudioChannels);
            Assert.Equal(0, mediaInfo.SampleRate);
            Assert.Equal("image2", mediaInfo.FormatName);
        }

        [Fact]
        public void Parse_ThrowsOnNullJson()
        {
            Assert.Throws<ArgumentException>(() => MediaInfo.Parse(null!));
        }

        [Fact]
        public void Parse_ThrowsOnEmptyJson()
        {
            Assert.Throws<ArgumentException>(() => MediaInfo.Parse(""));
        }

        [Fact]
        public void Parse_ThrowsOnWhitespaceJson()
        {
            Assert.Throws<ArgumentException>(() => MediaInfo.Parse("   "));
        }

        [Fact]
        public void Parse_SampleRateAsString_ParsesCorrectly()
        {
            // Test that sample_rate as string "48000" is parsed correctly
            var json = """
                {
                    "streams": [
                        {
                            "codec_type": "audio",
                            "codec_name": "aac",
                            "sample_rate": "48000",
                            "channels": 2
                        }
                    ],
                    "format": {
                        "format_name": "mp4",
                        "duration": "10.0"
                    }
                }
                """;

            var mediaInfo = MediaInfo.Parse(json);
            Assert.Equal(48000, mediaInfo.SampleRate);
        }

        [Fact]
        public void Parse_SampleRateAsNumber_ParsesCorrectly()
        {
            // Test that sample_rate as number 48000 is parsed correctly
            var json = """
                {
                    "streams": [
                        {
                            "codec_type": "audio",
                            "codec_name": "aac",
                            "sample_rate": 48000,
                            "channels": 2
                        }
                    ],
                    "format": {
                        "format_name": "mp4",
                        "duration": "10.0"
                    }
                }
                """;

            var mediaInfo = MediaInfo.Parse(json);
            Assert.Equal(48000, mediaInfo.SampleRate);
        }

        [Fact]
        public void Parse_FirstVideoStreamUsed_NotLast()
        {
            // Test that the first video stream is used, not the last
            var json = """
                {
                    "streams": [
                        {
                            "codec_type": "video",
                            "codec_name": "h264",
                            "width": 1920,
                            "height": 1080,
                            "r_frame_rate": "30/1"
                        },
                        {
                            "codec_type": "video",
                            "codec_name": "hevc",
                            "width": 3840,
                            "height": 2160,
                            "r_frame_rate": "60/1"
                        }
                    ],
                    "format": {
                        "format_name": "mp4",
                        "duration": "10.0"
                    }
                }
                """;

            var mediaInfo = MediaInfo.Parse(json);
            Assert.Equal("h264", mediaInfo.VideoCodec);
            Assert.Equal(1920, mediaInfo.Width);
            Assert.Equal(1080, mediaInfo.Height);
            Assert.Equal(30.0, mediaInfo.FrameRate);
        }

        [Fact]
        public void Parse_FirstAudioStreamUsed_NotLast()
        {
            // Test that the first audio stream is used, not the last
            var json = """
                {
                    "streams": [
                        {
                            "codec_type": "audio",
                            "codec_name": "aac",
                            "sample_rate": "48000",
                            "channels": 2
                        },
                        {
                            "codec_type": "audio",
                            "codec_name": "mp3",
                            "sample_rate": "44100",
                            "channels": 1
                        }
                    ],
                    "format": {
                        "format_name": "mp4",
                        "duration": "10.0"
                    }
                }
                """;

            var mediaInfo = MediaInfo.Parse(json);
            Assert.Equal("aac", mediaInfo.AudioCodec);
            Assert.Equal(48000, mediaInfo.SampleRate);
            Assert.Equal(2, mediaInfo.AudioChannels);
        }

        [Fact]
        public void Parse_MissingStreamProperties_DefaultsToZero()
        {
            // Test that missing width/height/channels/codec_name default to safe values
            var json = """
                {
                    "streams": [
                        {
                            "codec_type": "video"
                        },
                        {
                            "codec_type": "audio"
                        }
                    ],
                    "format": {
                        "format_name": "test",
                        "duration": "10.0"
                    }
                }
                """;

            var mediaInfo = MediaInfo.Parse(json);
            Assert.Null(mediaInfo.VideoCodec);
            Assert.Equal(0, mediaInfo.Width);
            Assert.Equal(0, mediaInfo.Height);
            Assert.Equal(0, mediaInfo.FrameRate);
            Assert.Null(mediaInfo.AudioCodec);
            Assert.Equal(0, mediaInfo.AudioChannels);
            Assert.Equal(0, mediaInfo.SampleRate);
        }

        [Fact]
        public void Parse_MissingFormatProperties_DefaultsToZero()
        {
            // Test that missing bit_rate and duration default to safe values
            var json = """
                {
                    "streams": [],
                    "format": {
                        "format_name": "test"
                    }
                }
                """;

            var mediaInfo = MediaInfo.Parse(json);
            Assert.Equal(TimeSpan.Zero, mediaInfo.Duration);
            Assert.Equal(0, mediaInfo.BitRate);
            Assert.Equal("test", mediaInfo.FormatName);
        }
    }
}