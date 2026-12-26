package main

import (
	"bufio"
	"context"
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"strconv"
	"strings"
	"time"

	"github.com/beeper/line/pkg/e2ee"
	"github.com/beeper/line/pkg/line"
	"golang.org/x/sys/windows"
)

func console() bool {
	var mode uint32
	return windows.GetConsoleMode(windows.Stdin, &mode) == nil && windows.GetConsoleMode(windows.Stdout, &mode) == nil
}
func ask(sc *bufio.Scanner, prompt string) string {
	fmt.Print(prompt)
	if !sc.Scan() {
		return ""
	}
	return sc.Text()
}
func promptMessage(sc *bufio.Scanner) string {
	text := ask(sc, "單則純文字（可用反斜線 n 換行，Enter 取消） > ")
	return strings.ReplaceAll(text, "\\n", "\n")
}
func confirm(sc *bufio.Scanner, preview any, action string) bool {
	if !console() {
		return false
	}
	var nonce [4]byte
	if _, err := rand.Read(nonce[:]); err != nil {
		return false
	}
	code := hex.EncodeToString(nonce[:])
	emit(preview)
	expiry := time.Now().Add(90 * time.Second)
	input := ask(sc, "請核對上方帳號、對象與內容。在 90 秒內輸入 "+code+" 確認"+action+"，其他輸入取消 > ")
	return input == code && time.Now().Before(expiry)
}
func bind(sc *bufio.Scanner, self string, all []peer, query string) string {
	list := suggestions(self, all, query, nil)
	if len(list) == 0 {
		return "CHOOSE_CONTACT"
	}
	for i, item := range list {
		fmt.Printf("%d. ", i+1)
		emit(item)
	}
	n, err := strconv.Atoi(ask(sc, "選擇編號，無法辨認請直接按 Enter 取消 > "))
	if err != nil || n < 1 || n > len(list) {
		return "CANCELLED"
	}
	x := list[n-1]
	p, status := selectPeer(self, all, x.Name, x.Ref, nil)
	if status != "OK" {
		return status
	}
	q := ask(sc, "本機別名 > ")
	if !validText(q, 100) {
		return "INVALID_ALIAS"
	}
	old, status := readAlias(self, q)
	if status != "OK" {
		return status
	}
	if old != nil && *old != p {
		return "ALIAS_CONFLICT"
	}
	for _, other := range all {
		if other.Mid != p.Mid && (key(other.Name) == key(q) || key(other.Original) == key(q)) {
			return "ALIAS_CONFLICT"
		}
	}
	if !confirm(sc, map[string]any{"account": digest(self), "alias": q, "contact": x}, "儲存本機別名") {
		return "CANCELLED"
	}
	if save(aliasName(self, q), binding{self, q, p}) != nil {
		return "SAVE_FAILED"
	}
	return "BOUND_LOCAL"
}

type prepareAPI interface {
	NegotiateE2EEPublicKey(string) (*line.E2EEPublicKey, error)
}
type sendAPI interface {
	SendMessage(int64, *line.Message) (*line.Message, error)
}
type sealer interface {
	MyKeyIDs() (int, int, error)
	RegisterPeerPublicKey(string, int, string)
	EncryptMessageV2(string, string, int, string, int, int, int, string) ([]string, error)
}

func prepare(c prepareAPI, m sealer, self string, p peer, text string) (*line.Message, string) {
	if !validText(strings.ReplaceAll(text, "\n", " "), 1000) || p.Mid == self || !strings.HasPrefix(p.Mid, "u") {
		return nil, "INVALID_TEXT"
	}
	pub, err := c.NegotiateE2EEPublicKey(p.Mid)
	if err != nil || pub == nil || pub.PublicKey == "" || pub.Expired {
		return nil, "SEALING_UNAVAILABLE"
	}
	rid, err := pub.KeyID.Int64()
	if err != nil || rid == 0 {
		return nil, "SEALING_UNAVAILABLE"
	}
	raw, local, err := m.MyKeyIDs()
	if err != nil || raw == 0 || local == 0 {
		return nil, "SEALING_UNAVAILABLE"
	}
	m.RegisterPeerPublicKey(p.Mid, int(rid), pub.PublicKey)
	chunks, err := m.EncryptMessageV2(p.Mid, self, local, pub.PublicKey, raw, int(rid), 0, text)
	if err != nil || len(chunks) < 5 {
		return nil, "SEALING_UNAVAILABLE"
	}
	now := strconv.FormatInt(time.Now().UnixMilli(), 10)
	return &line.Message{ID: "local-" + now, From: self, To: p.Mid, CreatedTime: json.Number(now), Chunks: chunks, ContentMetadata: map[string]string{"e2eeVersion": strconv.Itoa(e2ee.ChunksVersion(chunks))}}, "OK"
}

// The CLI preview route never gets a sendAPI or enters the confirmation code.
func sendOnce(c sendAPI, msg *line.Message, approved bool, stillValid func() bool) string {
	return sendSealed(c, msg, 0, approved, stillValid)
}
func sendSealed(c sendAPI, msg *line.Message, kind int, approved bool, stillValid func() bool) string {
	if !approved {
		return "CANCELLED"
	}
	if msg == nil || msg.Text != "" || msg.ToType != kind || !(kind == 0 && strings.HasPrefix(msg.To, "u") || kind == 2 && strings.HasPrefix(msg.To, "c")) || len(msg.Chunks) < 5 || !stillValid() {
		return "CHANGED"
	}
	sent, err := c.SendMessage(time.Now().UnixMilli()%1000000000, msg)
	if err != nil || sent == nil || sent.ID == "" || sent.To != msg.To || sent.From != msg.From || sent.ToType != kind {
		return "UNKNOWN_DO_NOT_RETRY"
	}
	return "ACCEPTED_CHECK_DELIVERY"
}
func interactiveSend(ctx context.Context, c *line.Client, s session, p peer, text string, msg *line.Message, sc *bufio.Scanner) string {
	if !console() {
		return "TERMINAL_REQUIRED"
	}
	approved := confirm(sc, map[string]string{"account": digest(s.Self), "name": p.Name, "original": p.Original, "ref": p.ref(s.Self), "message": text}, "傳送一則 LINE")
	deadline := time.Now().Add(20 * time.Second)
	return sendOnce(c, msg, approved, func() bool {
		v, status := localSession()
		if status != "PAIRED_LOCAL" || s.Self != v.Self || s.Access != v.Access {
			return false
		}
		profile, err := c.GetProfileContext(ctx)
		if err != nil || profile == nil || profile.Mid != s.Self {
			return false
		}
		list, _, status := directory(c, s.Self)
		target, ok := selectPeer(s.Self, list, p.Name, p.ref(s.Self), nil)
		return status == "OK" && ok == "OK" && target == p && ctx.Err() == nil && time.Now().Before(deadline)
	})
}
