'use strict';

// Completed messages stay mounted while the current response grows.
let renderedChat = null, renderedTurns = [], pendingTurn = null;
let followFrame = 0, followTime = 0, followingScroll = false;
const revealedChatNodes = new WeakSet();

function revealChat(node, delay = 0) {
  if (revealedChatNodes.has(node)) return;
  revealedChatNodes.add(node);
  softMotion(node, [{ opacity: 0, transform: 'translateY(5px)' },
    { opacity: 1, transform: 'none' }], { duration: 230, delay });
}

function turnSignature(turn) {
  // Attachment bodies may contain megabytes of base64. IDs are immutable.
  return JSON.stringify({ ...turn, attachments: turn.attachments?.map(file =>
    [file.id, file.name, file.mediaType]) });
}

function reconcileChildren(target, source) {
  let current = target.firstChild;
  for (const next of [...source.childNodes]) {
    if (!current) { target.append(next); continue; }
    if (current.nodeType !== next.nodeType || current.nodeName !== next.nodeName) {
      const after = current.nextSibling;
      current.replaceWith(next); current = after; continue;
    }
    if (!current.isEqualNode(next)) {
      if (current.nodeType === Node.TEXT_NODE) current.data = next.data;
      else if (current.nodeType === Node.ELEMENT_NODE) {
        for (const attribute of [...current.attributes])
          if (!next.hasAttribute(attribute.name)) current.removeAttribute(attribute.name);
        for (const attribute of next.attributes) current.setAttribute(attribute.name, attribute.value);
        reconcileChildren(current, next);
      }
    }
    current = current.nextSibling;
  }
  while (current) { const after = current.nextSibling; current.remove(); current = after; }
}

function refreshSteps(group, steps, seconds, checkpoint) {
  const next = stepsBlock(steps, seconds, checkpoint);
  if (!group) return next;
  group.firstChild.textContent = next.firstChild.textContent;
  const existing = [...group.children].slice(1);
  const incoming = [...next.children].slice(1);
  incoming.forEach((child, index) => {
    const old = existing[index];
    if (old?.outerHTML === child.outerHTML || old?.tagName === 'DETAILS' &&
      old.textContent === child.textContent && old.className === child.className) return;
    if (old) { child.open = old.open; old.replaceWith(child); }
    else { group.append(child); if (group.open) revealChat(child); }
  });
  existing.slice(incoming.length).forEach(node => node.remove());
  group.classList.remove('live-steps');
  return group;
}

function stopFollowing() {
  sticky = false;
  cancelAnimationFrame(followFrame); followFrame = 0;
  followingScroll = false;
  $('#down').hidden = false;
}

function scrollEnd(immediate = false) {
  if (!sticky) return;
  const feed = $('#feed');
  $('#down').hidden = true;
  if (immediate || !prefersMotion()) {
    cancelAnimationFrame(followFrame); followFrame = 0;
    followingScroll = true;
    feed.scrollTop = feed.scrollHeight;
    requestAnimationFrame(() => { if (!followFrame) followingScroll = false; });
    return;
  }
  if (followFrame) return;
  followTime = performance.now();
  const tick = time => {
    if (!sticky) { followFrame = 0; followingScroll = false; return; }
    const distance = Math.max(0, feed.scrollHeight - feed.clientHeight) - feed.scrollTop;
    const elapsed = Math.max(0, Math.min(64, time - followTime)); followTime = time;
    followingScroll = true;
    // At Windows scaling, subpixel increments can round to zero indefinitely.
    const step = Math.sign(distance) * Math.max(1, Math.abs(distance) * (1 - Math.exp(-elapsed / 55)));
    feed.scrollTop += !prefersMotion() || Math.abs(distance) <= 2 ? distance : step;
    if (Math.abs(distance) > 2) followFrame = requestAnimationFrame(tick);
    else {
      followFrame = 0;
      requestAnimationFrame(() => { if (!followFrame) followingScroll = false; });
    }
  };
  followFrame = requestAnimationFrame(tick);
}

function bindChatScroll() {
  const feed = $('#feed');
  $('#thread').addEventListener('toggle', event => {
    const details = event.target;
    if (details.tagName !== 'DETAILS' || !details.open) return;
    for (const child of details.children) if (child.tagName !== 'SUMMARY')
      softMotion(child, [{ opacity: 0, transform: 'translateY(-3px)' },
        { opacity: 1, transform: 'none' }], { duration: 180 });
  }, true);
  feed.onscroll = () => {
    if (followingScroll) return;
    sticky = feed.scrollHeight - feed.scrollTop - feed.clientHeight < 70;
    $('#down').hidden = sticky;
  };
  feed.addEventListener('wheel', event => { if (event.deltaY < 0) stopFollowing(); }, { passive: true });
  feed.addEventListener('touchstart', stopFollowing, { passive: true });
  feed.addEventListener('pointerdown', event => {
    // Grabbing the scrollbar is an explicit request to read elsewhere.
    if (event.target === feed) stopFollowing();
  });
  feed.addEventListener('keydown', event => {
    if (['ArrowUp', 'PageUp', 'Home'].includes(event.key)) stopFollowing();
  });
  new ResizeObserver(() => scrollEnd()).observe($('#thread'));
}
