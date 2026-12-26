#define _CRT_SECURE_NO_WARNINGS
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>
#include "tinyasr.h"
#include "opusfile.h"

#define MAX_OUT_SAMPLES (5 * 60 * 16000) /* 5 minutes @ 16 kHz (~18.3 MiB float) */

static void set_err(char *err, int err_len, const char *msg) {
    if (err && err_len > 0 && msg) {
        size_t n = strlen(msg);
        if (n >= (size_t)err_len) {
            n = (size_t)err_len - 1;
        }
        memcpy(err, msg, n);
        err[n] = '\0';
    }
}

static uint8_t *read_file_w(const wchar_t *path, size_t *out_len) {
    FILE *f;
    long size;
    uint8_t *buf;
    if (!path || !out_len) {
        return NULL;
    }
    *out_len = 0;
    f = _wfopen(path, L"rb");
    if (!f) {
        return NULL;
    }
    if (fseek(f, 0, SEEK_END) != 0) {
        fclose(f);
        return NULL;
    }
    size = ftell(f);
    if (size <= 0) {
        fclose(f);
        return NULL;
    }
    if (fseek(f, 0, SEEK_SET) != 0) {
        fclose(f);
        return NULL;
    }
    buf = (uint8_t *)malloc((size_t)size);
    if (!buf) {
        fclose(f);
        return NULL;
    }
    if (fread(buf, 1, (size_t)size, f) != (size_t)size) {
        free(buf);
        fclose(f);
        return NULL;
    }
    fclose(f);
    *out_len = (size_t)size;
    return buf;
}

/* Decode an Ogg/Opus file (48 kHz) into 16 kHz mono float samples using 3:1 averaging. */
static float *decode_ogg_to_16k(const wchar_t *ogg_path, size_t *out_samples, char *err, int err_len) {
    size_t file_len = 0;
    uint8_t *file_buf = read_file_w(ogg_path, &file_len);
    OggOpusFile *of = NULL;
    int op_err = 0;
    float *pcm = NULL;
    size_t cap = 16000 * 8;
    size_t count = 0;
    float frame_buf[5760 * 2]; /* up to 120ms stereo @ 48kHz */
    float acc = 0.0f;
    int acc_n = 0;

    *out_samples = 0;
    if (!file_buf || file_len == 0) {
        free(file_buf);
        set_err(err, err_len, "Cannot read voice file");
        return NULL;
    }

    of = op_open_memory(file_buf, file_len, &op_err);
    if (!of) {
        free(file_buf);
        set_err(err, err_len, "Invalid Opus/Ogg voice file");
        return NULL;
    }

    pcm = (float *)malloc(cap * sizeof(float));
    if (!pcm) {
        op_free(of);
        free(file_buf);
        set_err(err, err_len, "Out of memory decoding audio");
        return NULL;
    }

    for (;;) {
        int li = -1;
        int n = op_read_float_stereo(of, frame_buf, (int)(sizeof(frame_buf) / sizeof(frame_buf[0])));
        int i;
        (void)li;
        if (n == OP_HOLE) {
            continue;
        }
        if (n < 0) {
            break;
        }
        if (n == 0) {
            break;
        }
        for (i = 0; i < n; i++) {
            float mono = 0.5f * (frame_buf[i * 2] + frame_buf[i * 2 + 1]);
            acc += mono;
            acc_n++;
            if (acc_n == 3) {
                if (count >= MAX_OUT_SAMPLES) {
                    goto done;
                }
                if (count == cap) {
                    size_t new_cap = cap * 2;
                    float *next;
                    if (new_cap > MAX_OUT_SAMPLES) {
                        new_cap = MAX_OUT_SAMPLES;
                    }
                    next = (float *)realloc(pcm, new_cap * sizeof(float));
                    if (!next) {
                        free(pcm);
                        op_free(of);
                        free(file_buf);
                        set_err(err, err_len, "Out of memory growing audio buffer");
                        return NULL;
                    }
                    pcm = next;
                    cap = new_cap;
                }
                pcm[count++] = acc / 3.0f;
                acc = 0.0f;
                acc_n = 0;
            }
        }
    }

done:
    op_free(of);
    free(file_buf);
    *out_samples = count;
    return pcm;
}

__declspec(dllexport) uint32_t __cdecl tinyasr_bridge_version(void) {
    return tinyasr_version();
}

__declspec(dllexport) void * __cdecl tinyasr_bridge_load_files(
    const wchar_t *asr_path,
    const wchar_t *vad_path,
    const wchar_t *para_path,
    char *err,
    int err_len)
{
    size_t asr_len = 0, vad_len = 0, para_len = 0;
    uint8_t *asr_buf = NULL, *vad_buf = NULL, *para_buf = NULL;
    tinyasr_models *models = NULL;

    if (err && err_len > 0) {
        err[0] = '\0';
    }

    asr_buf = read_file_w(asr_path, &asr_len);
    if (!asr_buf || asr_len == 0) {
        set_err(err, err_len, "Cannot read ASR model file");
        return NULL;
    }

    vad_buf = read_file_w(vad_path, &vad_len);
    if (!vad_buf || vad_len == 0) {
        free(asr_buf);
        set_err(err, err_len, "Cannot read VAD model file");
        return NULL;
    }

    models = tinyasr_load(asr_buf, asr_len, vad_buf, vad_len, err, err_len > 0 ? (size_t)err_len : 0);
    free(asr_buf);
    free(vad_buf);

    if (!models) {
        return NULL;
    }

    if (para_path && para_path[0] != L'\0') {
        para_buf = read_file_w(para_path, &para_len);
        if (para_buf && para_len > 0) {
            tinyasr_set_para(models, para_buf, para_len, err, err_len > 0 ? (size_t)err_len : 0);
        }
        free(para_buf);
    }

    return models;
}

__declspec(dllexport) void __cdecl tinyasr_bridge_free(void *models) {
    if (models) {
        tinyasr_free((tinyasr_models *)models);
    }
}

/* Transcribes an Ogg/Opus voice file and writes newline-separated JSON word arrays into out_buf. */
__declspec(dllexport) int __cdecl tinyasr_bridge_transcribe_ogg(
    void *models,
    const wchar_t *ogg_path,
    const char *langs,
    uint32_t beam,
    char *out_buf,
    int out_len,
    char *err,
    int err_len)
{
    size_t pcm_len = 0;
    float *pcm = NULL;
    tinyasr_file *file = NULL;
    int pos = 0;

    if (err && err_len > 0) {
        err[0] = '\0';
    }
    if (!models || !ogg_path || !out_buf || out_len <= 1) {
        set_err(err, err_len, "Invalid arguments");
        return -1;
    }
    out_buf[0] = '\0';

    pcm = decode_ogg_to_16k(ogg_path, &pcm_len, err, err_len);
    if (!pcm) {
        return -1;
    }
    if (pcm_len == 0) {
        free(pcm);
        return 0;
    }

    file = tinyasr_file_new((const tinyasr_models *)models, pcm, pcm_len, langs, beam);
    free(pcm);
    if (!file) {
        set_err(err, err_len, "tinyasr_file_new failed");
        return -1;
    }

    for (;;) {
        const char *piece = tinyasr_file_next(file);
        size_t len;
        if (!piece) {
            break;
        }
        len = strlen(piece);
        if (pos + (int)len + 2 >= out_len) {
            break;
        }
        if (pos > 0) {
            out_buf[pos++] = '\n';
        }
        memcpy(out_buf + pos, piece, len);
        pos += (int)len;
        out_buf[pos] = '\0';
    }

    tinyasr_file_free(file);
    return pos;
}
