// The editor owns references only. The Windows host owns the original PNGs.
// A removed ID can reappear through Undo, but a paste cannot introduce a foreign ID.
export function attachmentIds(doc) {
  const ids = []
  doc.descendants((node, _position, parent) => {
    if (node.type.name === 'image') ids.push(parent === doc ? node.attrs.id : null)
  })
  return ids
}

export function acceptsAttachments(doc, known, limit) {
  const ids = attachmentIds(doc)
  return ids.length <= limit && ids.every(id => known.has(id)) && new Set(ids).size === ids.length
}

export function attachmentDelta(previous, next) {
  const was = new Set(previous.map(item => item.id))
  const now = new Set(next.map(item => item.id))
  return {
    removed: [...was].filter(id => !now.has(id)),
    restored: [...now].filter(id => !was.has(id)),
  }
}

export function sameText(before, after) {
  const blocks = doc => {
    const result = []
    doc.forEach(block => { if (block.type.name !== 'image') result.push(block) })
    return result
  }
  const left = blocks(before)
  const right = blocks(after)
  return left.length === right.length && left.every((block, index) => block.eq(right[index]))
}
