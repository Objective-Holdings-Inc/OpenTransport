// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
/* Independent cross-check of binary128 texts with GCC __float128 and libquadmath.
 * Input lines (tab separated, hex-encoded UTF-8 fields after id and mode): id, mode "read", token, expected.
 * Output lines: id, verdict ("skip" or the verdict computed here: bits:<32 hex>, reason:<code>). */
#include <quadmath.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int unhex(const char *s, char *out, size_t cap) {
    size_t n = strlen(s) / 2;
    if (n + 1 > cap) return -1;
    for (size_t i = 0; i < n; i++) {
        unsigned v;
        sscanf(s + 2 * i, "%2x", &v);
        out[i] = (char)v;
    }
    out[n] = 0;
    return (int)n;
}

static void bits_of(__float128 x, unsigned char out[16]) {
    unsigned char raw[16];
    memcpy(raw, &x, 16); /* little-endian host */
    for (int i = 0; i < 16; i++) out[i] = raw[15 - i];
}

/* shortest digits and point position: the least k whose correctly rounded k-digit text parses back to x */
static void shortest(__float128 x, char *digits, int *point) {
    char buf[128];
    for (int k = 1; k <= 40; k++) {
        quadmath_snprintf(buf, sizeof buf, "%.*Qe", k - 1, x);
        char *end;
        __float128 back = strtoflt128(buf, &end);
        if (back == x) {
            /* buf = d.ddd...e[+-]xx */
            char *e = strchr(buf, 'e');
            int ex = atoi(e + 1);
            int n = 0;
            for (char *p = buf; p < e; p++)
                if (*p >= '0' && *p <= '9') digits[n++] = *p;
            while (n > 1 && digits[n - 1] == '0') n--;
            digits[n] = 0;
            *point = ex + 1;
            return;
        }
    }
    digits[0] = 0;
    *point = 0;
}

static void layout(const char *digits, int n, char *out) {
    int k = (int)strlen(digits);
    char *o = out;
    if (k <= n && n <= 21) {
        o += sprintf(o, "%s", digits);
        for (int i = 0; i < n - k; i++) *o++ = '0';
        *o = 0;
    } else if (0 < n && n <= 21) {
        o += sprintf(o, "%.*s.%s", n, digits, digits + n);
    } else if (-6 < n && n <= 0) {
        o += sprintf(o, "0.");
        for (int i = 0; i < -n; i++) *o++ = '0';
        sprintf(o, "%s", digits);
    } else {
        if (k > 1) o += sprintf(o, "%c.%s", digits[0], digits + 1);
        else o += sprintf(o, "%c", digits[0]);
        int ex = n - 1;
        sprintf(o, "e%c%d", ex < 0 ? '-' : '+', abs(ex));
    }
}

int main(int argc, char **argv) {
    FILE *in = fopen(argv[1], "r");
    FILE *outf = fopen(argv[2], "w");
    if (!in || !outf) return 2;
    static char line[4096];
    while (fgets(line, sizeof line, in)) {
        line[strcspn(line, "\n")] = 0;
        if (!line[0]) continue;
        char *id = strtok(line, "\t");
        char *kind = strtok(NULL, "\t");
        char *mode = strtok(NULL, "\t");
        char *tokenHex = strtok(NULL, "\t");
        char verdict[256] = "skip";
        if (kind && mode && tokenHex && !strcmp(kind, "binary128") && !strcmp(mode, "read")) {
            char token[1024];
            unhex(tokenHex, token, sizeof token);
            if (strlen(token) > 44) {
                strcpy(verdict, "reason:too-long");
            } else {
                char *end;
                __float128 x = strtoflt128(token, &end);
                if (*end != 0) {
                    strcpy(verdict, "skip");
                } else if (isinfq(x) || isnanq(x)) {
                    strcpy(verdict, "reason:range");
                } else {
                    int negative = signbitq(x);
                    __float128 mag = negative ? -x : x;
                    char text[256];
                    if (mag == 0) strcpy(text, negative ? "-0" : "0");
                    else {
                        char digits[64];
                        int point;
                        shortest(mag, digits, &point);
                        char body[128];
                        layout(digits, point, body);
                        snprintf(text, sizeof text, "%s%s", negative ? "-" : "", body);
                    }
                    if (strcmp(text, token) != 0) {
                        strcpy(verdict, "reason:non-canonical-text");
                    } else {
                        unsigned char bits[16];
                        bits_of(x, bits);
                        char *v = verdict + sprintf(verdict, "bits:");
                        for (int i = 0; i < 16; i++) v += sprintf(v, "%02x", bits[i]);
                    }
                }
            }
        }
        fprintf(outf, "%s\t%s\n", id, verdict);
    }
    fclose(outf);
    return 0;
}
