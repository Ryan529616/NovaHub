package main

import (
	"bytes"
	"context"
	"encoding/base64"
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"github.com/beeper/line/pkg/e2ee"
	"github.com/beeper/line/pkg/line"
	"github.com/beeper/line/pkg/ltsm"
	"os"
	"testing"
)

// Only fresh, disposable keys and synthetic identities. No profile, files or network.
func syntheticDevice(t *testing.T, id uint32) (*e2ee.Manager, *line.E2EEPublicKey) {
	t.Helper()
	priv, pub, err := ltsm.GenerateKeyPair()
	if err != nil {
		t.Fatal(err)
	}
	// Pinned SDK test fixture format from pkg/runner.go encodeExportedKey.
	data := make([]byte, 76)
	copy(data, "LKEY")
	binary.BigEndian.PutUint32(data[4:], 1)
	binary.BigEndian.PutUint32(data[8:], id)
	copy(data[12:], priv)
	copy(data[44:], pub)
	m, err := e2ee.NewManager()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(m.Close)
	n := fmt.Sprint(id)
	if err = m.LoadMyKeyFromExportedMap(map[string]string{n: base64.StdEncoding.EncodeToString(data)}); err != nil {
		t.Fatal(err)
	}
	return m, &line.E2EEPublicKey{KeyID: json.Number(n), PublicKey: base64.StdEncoding.EncodeToString(pub)}
}

type loopback struct {
	fake
	a, b *line.E2EEPublicKey
}

func (l *loopback) NegotiateE2EEPublicKey(id string) (*line.E2EEPublicKey, error) {
	if id != "ub" {
		panic("peer")
	}
	return l.b, nil
}
func (l *loopback) GetE2EEPublicKey(id string, version, kid int) (*line.E2EEPublicKey, error) {
	if id != "ua" || kid != 11 {
		panic("sender")
	}
	return l.a, nil
}
func TestSyntheticLetterSealing(t *testing.T) {
	a, ap := syntheticDevice(t, 11)
	b, bp := syntheticDevice(t, 22)
	c := &loopback{a: ap, b: bp}
	body := "只有合成資料🍀"
	msg, status := prepare(c, a, "ua", peer{"ub", "乙", ""}, body)
	if status != "OK" || msg.Text != "" || len(msg.Chunks) < 5 {
		t.Fatal("prepare", status)
	}
	if got := decrypt(c, b, msg, "ua", false, map[int]bool{}); got != body {
		t.Fatal("incoming decryption failed")
	}
	if got := decrypt(c, a, msg, "ub", true, map[int]bool{}); got != body {
		t.Fatal("outgoing decryption failed")
	}
	if c.calls != 0 {
		t.Fatal("unexpected dispatch")
	}
}

type fake struct {
	ids      []string
	messages []*line.Message
	calls    int
	failed   bool
	page     []*line.Message
}

func (f *fake) GetAllContactIds() ([]string, error) { return f.ids, nil }
func (f *fake) GetContactsV2(ids []string) (*line.ContactsResponse, error) {
	f.calls++
	if len(ids) > 50 || f.failed {
		return nil, errors.New("refused")
	}
	r := &line.ContactsResponse{Contacts: map[string]line.ContactWrapper{}}
	for _, id := range ids {
		r.Contacts[id] = line.ContactWrapper{Contact: line.Contact{Mid: id, DisplayName: "Ann", DisplayNameOverridden: "王珮🍀"}}
	}
	return r, nil
}
func TestDirectory(t *testing.T) {
	f := &fake{ids: []string{"uself", "cgroup", "rroom", "u0"}}
	for i := 0; i < 55; i++ {
		f.ids = append(f.ids, fmt.Sprint("u", i))
	}
	all, ok, status := directory(f, "uself")
	if !ok || status != "OK" || f.calls != 2 || len(all) != 55 {
		t.Fatal("scope or batching")
	}
	for _, q := range []string{"王佩", "王珮", "🍀", "Ａｎｎ"} {
		c := suggestions("uself", all, q, nil)
		if len(c) != 5 || c[0].Original != "Ann" {
			t.Fatal("candidate", q)
		}
		if _, s := selectPeer("uself", all, q, "", nil); s != "CHOOSE_CONTACT" {
			t.Fatal("fuzzy became exact")
		}
	}
	if _, s := selectPeer("uself", all, "王珮🍀", "", nil); s != "AMBIGUOUS" {
		t.Fatal("duplicate names")
	}
	p := all[0]
	ref := p.ref("uself")
	if got, s := selectPeer("uself", all, p.Name, ref, nil); s != "OK" || got != p {
		t.Fatal("ref")
	}
	if _, s := selectPeer("different", all, p.Name, ref, nil); s == "OK" {
		t.Fatal("account mismatch")
	}
	if _, s := selectPeer("uself", all, "friend", "", &p); s != "OK" {
		t.Fatal("alias")
	}
	all[0].Name = "new"
	if _, s := selectPeer("uself", all, "friend", "", &p); s != "ALIAS_CHANGED" {
		t.Fatal("alias survived rename")
	}
	if _, s := selectPeer("uself", all, p.Name, ref, nil); s == "OK" {
		t.Fatal("stale ref")
	}
	f.failed = true
	if _, _, s := directory(f, "uself"); s == "OK" {
		t.Fatal("directory unavailable")
	}
}
func TestLocalProtection(t *testing.T) {
	t.Setenv("LOCALAPPDATA", t.TempDir())
	if _, s := localSession(); s != "LOGIN_REQUIRED" {
		t.Fatal(s)
	}
	sample := session{Self: "uself", Access: "SYNTHETIC_LOCAL_SAMPLE", Keys: map[string]string{"1": "SYNTHETIC_DATA"}}
	if save("session", sample) != nil {
		t.Fatal("save")
	}
	b, err := os.ReadFile(pathFor("session"))
	if err != nil || bytes.Contains(b, []byte(sample.Access)) {
		t.Fatal("plaintext")
	}
	if got, s := localSession(); s != "PAIRED_LOCAL" || got.Access != sample.Access {
		t.Fatal("dpapi")
	}
	p := peer{"utest", "名字", "name"}
	if save(aliasName("uself", "別名"), binding{"uself", "別名", p}) != nil {
		t.Fatal("alias save")
	}
	if a, s := readAlias("uself", "別名"); s != "OK" || a == nil || *a != p {
		t.Fatal("read alias")
	}
	if a, _ := readAlias("another", "別名"); a != nil {
		t.Fatal("cross account")
	}
	b[len(b)-1] ^= 1
	if os.WriteFile(pathFor("session"), b, 0600) != nil {
		t.Fatal("fixture")
	}
	if _, s := localSession(); s != "SESSION_INVALID" {
		t.Fatal("tamper")
	}
}
func (f *fake) GetRecentMessagesV2(id string, n int) ([]*line.Message, error) {
	if id != "upeer" {
		panic("wrong id")
	}
	return f.messages, nil
}
func (f *fake) GetPreviousMessagesV2WithRequest(_ context.Context, id string, cursor line.MessageIDWrapper, n int) ([]*line.Message, error) {
	if id != "upeer" || cursor.MessageID != "1" {
		panic("bad cursor")
	}
	f.calls++
	return f.page, nil
}
func (f *fake) GetE2EEPublicKey(string, int, int) (*line.E2EEPublicKey, error) {
	panic("unexpected key query")
}
func TestRead(t *testing.T) {
	p := peer{"upeer", "王珮🍀", "Ann"}
	f := &fake{}
	for i := 50; i >= 1; i-- {
		f.messages = append(f.messages, &line.Message{ID: fmt.Sprint(i), From: "upeer", To: "uself", Text: "demo", CreatedTime: json.Number(fmt.Sprint(i + 1000))})
	}
	f.messages[0].From = "uself"
	f.messages[0].To = "upeer"
	f.messages[1].ContentType = 2
	f.messages[2].Chunks = []string{"invalid"}
	f.page = []*line.Message{f.messages[49], {ID: "old", From: "upeer", To: "uself", Text: "old", CreatedTime: "400"}}
	r := history(context.Background(), f, nil, "uself", p, 2)
	if r.Status != "OK" || len(r.Rows) != 49 || r.Rows[48].Who != "me" || r.Rows[0].Text != "old" || r.Unreadable != 1 || r.NonText != 1 || f.calls != 1 {
		t.Fatal("wrong page")
	}
	f.messages[25].To = "other"
	r = history(context.Background(), f, nil, "uself", p, 2)
	if r.Status != "WRONG_THREAD" || len(r.Rows) > 0 {
		t.Fatal("mixed room")
	}
}
func (f *fake) NegotiateE2EEPublicKey(id string) (*line.E2EEPublicKey, error) {
	if f.failed {
		return nil, errors.New("no sealing")
	}
	return &line.E2EEPublicKey{KeyID: "44", PublicKey: "synthetic"}, nil
}
func (f *fake) MyKeyIDs() (int, int, error)               { return 5, 6, nil }
func (f *fake) RegisterPeerPublicKey(string, int, string) {}
func (f *fake) EncryptMessageV2(string, string, int, string, int, int, int, string) ([]string, error) {
	return []string{"AA==", "AQ==", "Ag==", "Aw==", "BA=="}, nil
}
func (f *fake) SendMessage(_ int64, msg *line.Message) (*line.Message, error) {
	f.calls++
	if f.failed {
		return nil, errors.New("timeout")
	}
	return &line.Message{ID: "ok", To: msg.To, From: msg.From}, nil
}
func TestNoSendBeforeApproval(t *testing.T) {
	p := peer{"upeer", "friend", ""}
	f := &fake{}
	msg, s := prepare(f, f, "uself", p, "SYNTHETIC_MESSAGE")
	if s != "OK" || msg.Text != "" || len(msg.Chunks) != 5 || f.calls != 0 {
		t.Fatal("preview wrote")
	}
	if sendOnce(f, msg, false, func() bool { return true }) != "CANCELLED" || f.calls != 0 {
		t.Fatal("cancel")
	}
	if sendOnce(f, msg, true, func() bool { return false }) != "CHANGED" || f.calls != 0 {
		t.Fatal("changed")
	}
	if sendOnce(f, msg, true, func() bool { return true }) != "ACCEPTED_CHECK_DELIVERY" || f.calls != 1 {
		t.Fatal("fake send")
	}
	f.failed = true
	if sendOnce(f, msg, true, func() bool { return true }) != "UNKNOWN_DO_NOT_RETRY" || f.calls != 2 {
		t.Fatal("retry")
	}
	if m, _ := prepare(f, f, "uself", p, "demo"); m != nil {
		t.Fatal("downgrade")
	}
}
