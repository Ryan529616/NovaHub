// Windows only. The session belongs to Relay's own paired device.
package main

import (
	"context"
	"encoding/base64"
	"encoding/json"
	"errors"
	"io"
	"log"
	"os"
	"path/filepath"
	"runtime"
	"time"
	"unsafe"

	"github.com/beeper/line/pkg/e2ee"
	"github.com/beeper/line/pkg/line"
	"github.com/rs/zerolog"
	"github.com/skip2/go-qrcode"
	"golang.org/x/sys/windows"
)

type session struct {
	Self, Access string
	Keys         map[string]string
	Refresh      string   `json:",omitempty"`
	Pending      *renewal `json:",omitempty"`
}

func pathFor(name string) string {
	return filepath.Join(os.Getenv("LOCALAPPDATA"), "Relay", "LINE", name+".dpapi")
}
func dpapi(data []byte, protect bool) ([]byte, error) {
	if len(data) == 0 || len(data) > 16777216 {
		return nil, errors.New("length")
	}
	in := windows.DataBlob{Size: uint32(len(data)), Data: &data[0]}
	var out windows.DataBlob
	var err error
	if protect {
		err = windows.CryptProtectData(&in, nil, nil, 0, nil, windows.CRYPTPROTECT_UI_FORBIDDEN, &out)
	} else {
		err = windows.CryptUnprotectData(&in, nil, nil, 0, nil, windows.CRYPTPROTECT_UI_FORBIDDEN, &out)
	}
	runtime.KeepAlive(data)
	if err != nil {
		return nil, err
	}
	defer windows.LocalFree(windows.Handle(unsafe.Pointer(out.Data)))
	b := unsafe.Slice(out.Data, int(out.Size))
	defer clear(b)
	return append([]byte(nil), b...), nil
}
func save(name string, v any) error {
	b, e := json.Marshal(v)
	if e != nil {
		return e
	}
	defer clear(b)
	enc, e := dpapi(b, true)
	if e != nil {
		return e
	}
	dest := pathFor(name)
	dir := filepath.Dir(dest)
	if e = os.MkdirAll(dir, 0700); e != nil {
		return e
	}
	f, e := os.CreateTemp(dir, ".protected-*")
	if e != nil {
		return e
	}
	defer os.Remove(f.Name())
	_, e = f.Write(enc)
	if e == nil {
		e = f.Sync()
	}
	ce := f.Close()
	if e != nil {
		return e
	}
	if ce != nil {
		return ce
	}
	return os.Rename(f.Name(), dest)
}
func load(name string, v any) error {
	data, e := os.ReadFile(pathFor(name))
	if e != nil {
		return e
	}
	b, e := dpapi(data, false)
	if e != nil {
		return e
	}
	defer clear(b)
	return json.Unmarshal(b, v)
}
func localSession() (session, string) {
	var s session
	e := load("session", &s)
	if errors.Is(e, os.ErrNotExist) {
		return session{}, "LOGIN_REQUIRED"
	}
	if e != nil || s.Access == "" || s.Self == "" || len(s.Keys) == 0 {
		return session{}, "SESSION_INVALID"
	}
	return s, "PAIRED_LOCAL"
}
func emit(v any) {
	if json.NewEncoder(os.Stdout).Encode(v) != nil {
		os.Exit(1)
	}
}
func done(status string) { emit(map[string]string{"status": status}) }
func login(ctx context.Context) string {
	c := line.NewClient("")
	id, qr, err := c.StartQRLogin(ctx)
	if err != nil || qr == nil || qr.CallbackURL == "" {
		return "QR_UNAVAILABLE"
	}
	defer c.LoginAttempt.Close()
	pic, err := qrcode.Encode(qr.CallbackURL, qrcode.Medium, 430)
	if err != nil {
		return "QR_UNAVAILABLE"
	}
	emit(map[string]string{"status": "QR", "image": base64.StdEncoding.EncodeToString(pic)})
	for i := 0; i < max(1, min(qr.LongPollingMaxCount, 10)); i++ {
		err = c.CheckQRCodeVerifiedContext(ctx, id, time.Duration(qr.LongPollingIntervalSeconds)*time.Second)
		if err == nil {
			break
		}
		if !line.IsQRLoginPollExpired(err) || ctx.Err() != nil {
			return "SCAN_EXPIRED"
		}
		select {
		case <-ctx.Done():
			return "SCAN_EXPIRED"
		case <-time.After(time.Second):
		}
	}
	if err != nil {
		return "SCAN_EXPIRED"
	}
	ok, err := c.VerifyQRCertificate(ctx, id, "")
	if err != nil {
		return "VERIFY_FAILED"
	}
	if !ok {
		pin, err := c.CreatePinCode(ctx, id)
		if err != nil || pin == "" {
			return "VERIFY_FAILED"
		}
		emit(map[string]string{"status": "PIN", "code": pin})
		if c.CheckPinCodeVerifiedContext(ctx, id) != nil {
			return "VERIFY_FAILED"
		}
	}
	done("CHECK")
	res, err := c.QRCodeLoginV2(ctx, id)
	if err != nil || res == nil {
		return "LOGIN_FAILED"
	}
	token := res.AuthToken
	if token == "" && res.TokenV3IssueResult != nil {
		token = res.TokenV3IssueResult.AccessToken
	}
	if token == "" || res.Attempt == nil {
		return "LOGIN_FAILED"
	}
	v := line.NewClient(token)
	v.LoginAttempt = res.Attempt
	profile, err := v.GetProfileContext(ctx)
	if err != nil || profile == nil || profile.Mid == "" || (res.Mid != "" && res.Mid != profile.Mid) {
		return "PROFILE_FAILED"
	}
	if res.NoE2EE {
		return "SEALING_UNAVAILABLE"
	}
	mgr := e2ee.NewManagerWithRunner(res.Attempt.Runner)
	keys, err := mgr.InitFromLoginKeyChain(res.E2EEPublicKey, res.EncryptedKeyChain)
	if err != nil || len(keys) == 0 {
		return "SEALING_UNAVAILABLE"
	}
	check, err := e2ee.NewManager()
	if err != nil {
		return "SEALING_UNAVAILABLE"
	}
	defer check.Close()
	if check.LoadMyKeyFromExportedMap(keys) != nil {
		return "SEALING_UNAVAILABLE"
	}
	if _, _, err = check.MyKeyIDs(); err != nil {
		return "SEALING_UNAVAILABLE"
	}
	next := session{Self: profile.Mid, Access: token, Keys: keys}
	if res.TokenV3IssueResult != nil && res.TokenV3IssueResult.AccessToken == token {
		next.Refresh = res.TokenV3IssueResult.RefreshToken
	}
	return lockedSession(func() string {
		if save("session", next) != nil {
			return "SAVE_FAILED"
		}
		return "PAIRED"
	})
}
func main() {
	log.SetOutput(io.Discard)
	zerolog.SetGlobalLevel(zerolog.Disabled)
	defer func() {
		if recover() != nil {
			done("FAILED_CLOSED")
		}
	}()
	if !filepath.IsAbs(os.Getenv("LOCALAPPDATA")) || line.DefaultDevice.Name != "ANDROIDSECONDARY" || line.DefaultDevice.ModelName != "Pixel 8" {
		done("DEVICE_UNSUPPORTED")
		return
	}
	if len(os.Args) != 2 {
		done("INVALID_ACTION")
		return
	}
	ctx, cancel := context.WithTimeout(context.Background(), 4*time.Minute)
	defer cancel()
	switch os.Args[1] {
	case "verify":
		verifyProfile(ctx)
	case "pair-ui":
		var req struct{ Consent string }
		if t, _ := windows.GetFileType(windows.Stdout); t != windows.FILE_TYPE_PIPE || json.NewDecoder(io.LimitReader(os.Stdin, 256)).Decode(&req) != nil || req.Consent != "pair-this-device" {
			done("USE_LOGIN_WINDOW")
			return
		}
		done(login(ctx))
	case "status":
		_, status := localSession()
		done(status)
	default:
		run(ctx, os.Args[1])
	}
}
