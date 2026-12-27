"""Owner-only, reversible removal of group rooms. No background purge."""
from contextlib import contextmanager
import sqlite3

from hub import check, now

# Native actors may be outside the room task queue during a send. Do not
# remove their owning message while completion is still possible.
IN_FLIGHT = ("preparing","tool_approval","dot_preparing","dot_sending","dot_waiting","dot_read",
             "native_preparing","native_sending","native_waiting","native_read")


def listings(db):
    return [dict(row) for row in db.execute("""
        SELECT r.id,r.name,g.rev,t.deleted_at AS deletedAt,t.was_archived AS wasArchived,
          (SELECT count(*) FROM messages WHERE room=r.id) AS messageCount,
          (SELECT count(*) FROM attachments WHERE scope=r.id) AS fileCount,
          (SELECT max(ts) FROM messages WHERE room=r.id) AS latest,
          (SELECT coalesce(max(seq),0) FROM messages WHERE room=r.id) AS lastSeq
        FROM room_trash t JOIN rooms r ON t.room=r.id JOIN room_rules g ON g.room=r.id
        WHERE r.kind='group' AND r.archived=1 ORDER BY t.deleted_at DESC,r.rowid DESC""")]


def check_idle(rooms,rid):
    check(not any(k[0]==rid and not t.done() for k,t in rooms.jobs.items()),
          "有 Agent 正在處理提問，請等這一輪完成或先處理工具申請。")
    params=",".join("?" for _ in IN_FLIGHT)
    check(not rooms.db.execute(f"""SELECT 1 FROM deliveries d JOIN messages m ON m.id=d.mid
        WHERE m.room=? AND d.state IN ({params}) LIMIT 1""",(rid,*IN_FLIGHT)).fetchone(),
        "原生直送仍在處理，請稍後再試。")
    uploads=rooms.hub.uploads
    check(not any(row[0] in uploads.active for row in uploads.db.execute(
        "SELECT batch FROM batches WHERE room=?",(rid,))),"附件正在處理，請稍後再試。")


@contextmanager
def upload_store(rooms,purge):
    db=rooms.db
    if purge:
        db.execute("ATTACH DATABASE ? AS staging",(str(rooms.hub.folder/"pending-uploads.sqlite3"),))
    try:
        yield
    finally:
        if purge:db.execute("DETACH DATABASE staging")


def purge_group(db,rid):
    # Delete only the selected local room. Sign-ins and other rooms must not be touched.
    mids="SELECT id FROM messages WHERE room=?"
    db.execute("DELETE FROM staging.batches WHERE room=?",(rid,))
    db.execute("DELETE FROM attachments WHERE scope=?",(rid,))
    for table in ("turn_requests","deliveries","room_reads","audience","room_info",
                  "dot_direct_turns","native_turns"):
        db.execute(f"DELETE FROM {table} WHERE mid IN ({mids})",(rid,))
    db.execute("DELETE FROM messages WHERE room=?",(rid,))
    db.execute("DELETE FROM visitor_prefs WHERE person IN (SELECT id FROM visitors WHERE room=?)",(rid,))
    for table in ("invite_links","visitors","capability_blocks","codex_prefs","claude_prefs",
                  "neon_prefs","room_roles","room_rules","room_trash"):
        db.execute(f"DELETE FROM {table} WHERE room=?",(rid,))
    if rid=="lounge":
        db.execute("INSERT OR IGNORE INTO changes_applied(name) VALUES('removed-default-lounge')")
    check(db.execute("DELETE FROM rooms WHERE id=? AND kind='group' AND archived=1",
                     (rid,)).rowcount==1,"無法移除這個聊天室。")


async def change(rooms,data):
    op=data["action"]
    check(op in ("trashRooms","restoreRooms","purgeRoom"),"未知的聊天室操作。")
    purge=op=="purgeRoom"
    check(set(data)==({"action","rooms","confirm"} if purge else {"action","rooms"}),"刪除請求不完整。")
    targets=data.get("rooms")
    check(type(targets) is list and 1<=len(targets)<=100 and (not purge or len(targets)==1),
          "請選取聊天室，永久刪除僅能逐間確認。")
    db=rooms.db
    ids={}
    async with rooms.hub.lock:
        for item in targets:
            check(isinstance(item,dict) and set(item)==({"id","rev","lastSeq","messageCount","fileCount"} if op=="trashRooms" else {"id","rev"}) and
                  type(item["id"]) is str and type(item["rev"]) is int and item["id"] not in ids,
                  "聊天室清單有誤，請重新選取。")
            rid=item["id"]
            cfg=rooms.config(rid)
            check(item["rev"]==cfg["rev"],"聊天室已有變更，請重新確認。")
            old=db.execute("SELECT * FROM room_trash WHERE room=?",(rid,)).fetchone()
            check((old is None) if op=="trashRooms" else (old is not None and cfg["archived"]),
                  "聊天室狀態已變更，請重新整理。")
            if op=="trashRooms":
                current=db.execute("""SELECT coalesce(max(seq),0),count(*),(SELECT count(*) FROM attachments WHERE scope=?)
                    FROM messages WHERE room=?""",(rid,rid)).fetchone()
                check(tuple(current)==(item["lastSeq"],item["messageCount"],item["fileCount"]),"訊息或附件有更新，請重新確認。")
            check_idle(rooms,rid)
            if purge:
                last=db.execute("SELECT coalesce(max(seq),0) FROM messages WHERE room=?",(rid,)).fetchone()[0]
                check(data["confirm"]==dict(id=rid,name=cfg["name"],deletedAt=old["deleted_at"],lastSeq=last),
                      "請核對垃圾桶中最新的聊天室和訊息，再確認永久刪除。")
            ids[rid]=(cfg,old)
        # No await between validating the entire batch and committing it.
        try:
            with upload_store(rooms,purge),db:
                for rid,(cfg,old) in ids.items():
                    if purge:
                        purge_group(db,rid)
                    elif op=="restoreRooms":
                        db.execute("UPDATE rooms SET archived=? WHERE id=?",(old["was_archived"],rid))
                        db.execute("UPDATE room_rules SET rev=rev+1 WHERE room=?",(rid,))
                        db.execute("DELETE FROM room_trash WHERE room=?",(rid,))
                    else:
                        db.execute("INSERT INTO room_trash VALUES(?,?,?)",(rid,now(),cfg["archived"]))
                        db.execute("UPDATE rooms SET archived=1 WHERE id=?",(rid,))
                        rooms.invalidate(rid)
                        db.execute("UPDATE visitors SET phase='removed',digest=NULL WHERE room=?",(rid,))
                        db.execute("UPDATE invite_links SET digest=NULL WHERE room=?",(rid,))
        except sqlite3.Error as exc:
            raise ValueError("聊天室資料仍在使用中或有相依紀錄，請重新整理後再試。") from exc
    for rid in ids:
        if op=="trashRooms":
            for room,actor in list(rooms.presence.typing):
                if room==rid:rooms.presence.stop(room,actor)
            await rooms.reset(rid)
        if purge:
            for key in [k for k in rooms.agent_locks if k[0]==rid]:rooms.agent_locks.pop(key,None)
    return {"ids":list(ids)}

