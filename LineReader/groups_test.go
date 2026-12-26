package main

import (
	"context"
	"encoding/json"
	"github.com/beeper/line/pkg/line"
	"strings"
	"testing"
)

type groupFixture struct {
	fake
	chats     []line.Chat
	tombstone bool
	group     *line.E2EEGroupSharedKey
	pub       map[string]*line.E2EEPublicKey
}

func (f *groupFixture) GetAllChatMids(member, invite bool) (*line.GetAllChatMidsResponse, error) {
	if !member || invite {
		panic("invited rooms")
	}
	return &line.GetAllChatMidsResponse{MemberChatMids: []string{"ctest", "cdup", "rroom", "ufriend"}, InvitedChatMids: []string{"cprivate"}}, nil
}
func (f *groupFixture) GetChats(ids []string, members, invite bool) (*line.GetChatsResponse, error) {
	if invite {
		panic("invitees")
	}
	res := &line.GetChatsResponse{}
	for _, id := range ids {
		for _, x := range f.chats {
			if x.ChatMid == id {
				res.Chats = append(res.Chats, x)
			}
		}
	}
	return res, nil
}
func (f *groupFixture) GetE2EEPublicKey(mid string, ver, id int) (*line.E2EEPublicKey, error) {
	return f.pub[mid], nil
}
func (f *groupFixture) GetE2EEGroupSharedKey(id string, key int) (*line.E2EEGroupSharedKey, error) {
	if id != "ctest" || key != 77 {
		panic("wrong key")
	}
	return f.group, nil
}
func (f *groupFixture) GetLastE2EEGroupSharedKey(id string) (*line.E2EEGroupSharedKey, error) {
	return f.GetE2EEGroupSharedKey(id, 77)
}
func (f *groupFixture) GetRecentMessagesV2(id string, n int) ([]*line.Message, error) {
	if id != "ctest" {
		panic("other room")
	}
	return f.messages[:min(n, len(f.messages))], nil
}
func TestGroupScope(t *testing.T) {
	c := &groupFixture{chats: []line.Chat{{ChatMid: "ctest", ChatName: "測試小組", Extra: line.ChatExtra{GroupExtra: &line.GroupExtra{MemberMids: line.FlexibleMidMap{"ua": true, "ub": true}}}}, {ChatMid: "cdup", ChatName: "測試小組"}}}
	all, status := groups(c)
	if status != "OK" || len(all) != 2 {
		t.Fatal(status)
	}
	p := all[0]
	if _, s := selectPeer("ua", all, p.Name, "", nil); s != "AMBIGUOUS" {
		t.Fatal(s)
	}
	if _, s := selectPeer("ub", all, p.Name, p.ref("ua"), nil); s == "OK" {
		t.Fatal("account mismatch")
	}
	before, _ := groupSnapshot(c, "ua", p)
	c.chats[0].Extra.GroupExtra.MemberMids["ud"] = true
	if after, _ := groupSnapshot(c, "ua", p); before == "" || before == after {
		t.Fatal("roster")
	}
	c.messages = []*line.Message{{ID: "1", From: "ub", To: "ctest", ToType: 2, CreatedTime: "100", Text: "測試", ContentMetadata: map[string]string{"MENTION": `{"MENTIONEES":[{"M":"ua"}]}`}, RelatedMessageID: "0"}, {ID: "2", From: "ud", To: "ctest", ToType: 2, CreatedTime: "99", Text: "同名"}}
	k := &groupKeys{c, nil, "ua", "ctest", map[string]bool{}}
	r := readHistory(context.Background(), c, nil, "ua", p, 1, k)
	authorLabels(c, "ua", p, &r)
	if len(r.Rows) != 2 || !r.Rows[1].MentionsMe || !r.Rows[1].IsReply || r.Rows[0].Author == r.Rows[1].Author {
		t.Fatal("actor")
	}
	buf, _ := json.Marshal(r)
	if strings.Contains(string(buf), "ctest") || strings.Contains(string(buf), "\"ub\"") {
		t.Fatal("MID leak")
	}
	head := headID(c, p)
	c.messages[0].ID = "3"
	if headID(c, p) == head {
		t.Fatal("new message")
	}
	c.messages[1].To = "cdup"
	mixed := readHistory(context.Background(), c, nil, "ua", p, 1, k)
	if mixed.Status != "WRONG_THREAD" || len(mixed.Rows) != 0 {
		t.Fatal("mixed history")
	}
}
func TestGroupSealing(t *testing.T) {
	a, ap := syntheticDevice(t, 11)
	b, bp := syntheticDevice(t, 22)
	wrapped, err := a.WrapRegistrationGroupKey([]string{ap.PublicKey, bp.PublicKey})
	if err != nil {
		t.Fatal(err)
	}
	key := func(mid string, id int, wrapped string) *line.E2EEGroupSharedKey {
		return &line.E2EEGroupSharedKey{GroupKeyID: 77, Creator: "ua", CreatorKeyID: 11, Receiver: mid, ReceiverKeyID: id, EncryptedSharedKey: wrapped, SpecVersion: 2}
	}
	c := &groupFixture{group: key("ua", 11, wrapped[0]), pub: map[string]*line.E2EEPublicKey{"ua": ap, "ub": bp}}
	k := &groupKeys{c, a, "ua", "ctest", map[string]bool{}}
	msg, s := k.seal("synthetic\ntext")
	if s != "OK" || msg.Text != "" || msg.ToType != 2 {
		t.Fatal(s)
	}
	c.group = key("ub", 22, wrapped[1])
	recv := &groupKeys{c, b, "ub", "ctest", map[string]bool{}}
	if recv.body(msg) != "synthetic\ntext" {
		t.Fatal("decrypt")
	}
	c.group = nil
	if x, _ := k.seal("test"); x != nil {
		t.Fatal("no downgrade")
	}
	if sendOnce(c, msg, true, func() bool { return true }) != "CHANGED" || sendSealed(c, msg, 2, false, func() bool { return true }) != "CANCELLED" || sendSealed(c, msg, 2, true, func() bool { return false }) != "CHANGED" || c.calls != 0 {
		t.Fatal("unexpected send")
	}
}
