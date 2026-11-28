import type { IfStepEntry, LoopStepEntry, StepEntry } from '../../types/stepEntry';

/**
 * The tree of a sequence (feature 208). The top list holds sequence steps (a loop or an if holds its
 * entry in `loopEntry` or `ifEntry`). The blocks hold step entries as children. All ids are unique.
 * Each function here is pure and works by step id.
 */
export type TreeStep = {
  id: string;
  stepId: string;
  stepType: 'Action' | 'Loop' | 'Break' | 'If';
  loopEntry?: LoopStepEntry;
  ifEntry?: IfStepEntry;
};

export type StepBranch = 'root' | 'body' | 'then' | 'else';

export type StepScope = {
  /** The id of the block that holds the step, or "root" for a top step. */
  ownerId: string;
  branch: StepBranch;
  index: number;
  length: number;
};

export type FoundStep<T extends TreeStep> = {
  /** A top step (a sequence step) or a child (a step entry). */
  node: T | StepEntry;
  isTop: boolean;
  scope: StepScope;
};

type AnyNode = TreeStep | StepEntry;

type Slot = {
  branch: Exclude<StepBranch, 'root'>;
  list: StepEntry[];
  /** Returns a copy of the node with another list in this slot. */
  withList: (list: StepEntry[]) => AnyNode;
};

const isTopNode = (node: AnyNode): node is TreeStep => 'stepType' in node;

const slotsOf = (node: AnyNode): Slot[] => {
  if (isTopNode(node)) {
    if (node.stepType === 'Loop' && node.loopEntry) {
      const loop = node.loopEntry;
      return [{ branch: 'body', list: loop.body, withList: (body) => ({ ...node, loopEntry: { ...loop, body } }) }];
    }
    if (node.stepType === 'If' && node.ifEntry) {
      const ifEntry = node.ifEntry;
      const slots: Slot[] = [{ branch: 'then', list: ifEntry.body, withList: (body) => ({ ...node, ifEntry: { ...ifEntry, body } }) }];
      if (ifEntry.elseBody !== undefined) {
        slots.push({ branch: 'else', list: ifEntry.elseBody, withList: (elseBody) => ({ ...node, ifEntry: { ...ifEntry, elseBody } }) });
      }
      return slots;
    }
    return [];
  }
  if (node.type === 'Loop') {
    return [{ branch: 'body', list: node.body, withList: (body) => ({ ...node, body }) }];
  }
  if (node.type === 'If') {
    const slots: Slot[] = [{ branch: 'then', list: node.body, withList: (body) => ({ ...node, body }) }];
    if (node.elseBody !== undefined) {
      slots.push({ branch: 'else', list: node.elseBody, withList: (elseBody) => ({ ...node, elseBody }) });
    }
    return slots;
  }
  return [];
};

/** The numbers of all steps: "1", "2", then "2.1", "2.2" for children. Else children continue after the then children. */
export const numberSteps = <T extends TreeStep>(steps: T[]): Map<string, string> => {
  const numbers = new Map<string, string>();
  const walk = (node: AnyNode, number: string) => {
    numbers.set(node.id, number);
    let offset = 0;
    for (const slot of slotsOf(node)) {
      slot.list.forEach((child, index) => walk(child, `${number}.${offset + index + 1}`));
      if (slot.branch === 'then') offset = slot.list.length;
    }
  };
  steps.forEach((step, index) => walk(step, String(index + 1)));
  return numbers;
};

/** All step ids of the tree, in display order. */
export const collectTreeIds = <T extends TreeStep>(steps: T[]): string[] => {
  const ids: string[] = [];
  const walk = (node: AnyNode) => {
    ids.push(node.id);
    slotsOf(node).forEach((slot) => slot.list.forEach(walk));
  };
  steps.forEach(walk);
  return ids;
};

/** The step with this id and its place. Returns null when no step has this id. */
export const findStep = <T extends TreeStep>(steps: T[], id: string): FoundStep<T> | null => {
  const topIndex = steps.findIndex((s) => s.id === id);
  if (topIndex !== -1) {
    return { node: steps[topIndex], isTop: true, scope: { ownerId: 'root', branch: 'root', index: topIndex, length: steps.length } };
  }
  const search = (owner: AnyNode): FoundStep<T> | null => {
    for (const slot of slotsOf(owner)) {
      const index = slot.list.findIndex((c) => c.id === id);
      if (index !== -1) {
        return { node: slot.list[index], isTop: false, scope: { ownerId: owner.id, branch: slot.branch, index, length: slot.list.length } };
      }
      for (const child of slot.list) {
        const found = search(child);
        if (found) return found;
      }
    }
    return null;
  };
  for (const step of steps) {
    const found = search(step);
    if (found) return found;
  }
  return null;
};

type ListOp = (list: AnyNode[], index: number) => AnyNode[];

/** Applies `op` to the list that holds the step. Returns null when the step is not in the tree. */
const editListOf = <T extends TreeStep>(steps: T[], id: string, op: ListOp): T[] | null => {
  const topIndex = steps.findIndex((s) => s.id === id);
  if (topIndex !== -1) return op(steps, topIndex) as T[];

  const editNode = (node: AnyNode): AnyNode | null => {
    for (const slot of slotsOf(node)) {
      const index = slot.list.findIndex((c) => c.id === id);
      if (index !== -1) return slot.withList(op(slot.list, index) as StepEntry[]);
      for (let i = 0; i < slot.list.length; i += 1) {
        const edited = editNode(slot.list[i]);
        if (edited) {
          const next = slot.list.slice();
          next[i] = edited as StepEntry;
          return slot.withList(next);
        }
      }
    }
    return null;
  };

  for (let i = 0; i < steps.length; i += 1) {
    const edited = editNode(steps[i]);
    if (edited) {
      const next = steps.slice();
      next[i] = edited as T;
      return next;
    }
  }
  return null;
};

/** Replaces the step with this id. The same list is returned when no step has this id. */
export const replaceStep = <T extends TreeStep>(steps: T[], id: string, next: T | StepEntry): T[] =>
  editListOf(steps, id, (list, index) => list.map((item, i) => (i === index ? (next as AnyNode) : item))) ?? steps;

/** Removes the step with this id (and its children). */
export const removeStep = <T extends TreeStep>(steps: T[], id: string): T[] =>
  editListOf(steps, id, (list, index) => list.filter((_, i) => i !== index)) ?? steps;

/** Moves the step one place up (-1) or down (+1) in its list. Nothing moves at the ends. */
export const moveStep = <T extends TreeStep>(steps: T[], id: string, delta: -1 | 1): T[] =>
  editListOf(steps, id, (list, index) => {
    const target = index + delta;
    if (target < 0 || target >= list.length) return list;
    const next = list.slice();
    [next[index], next[target]] = [next[target], next[index]];
    return next;
  }) ?? steps;

export type DuplicateOptions<T extends TreeStep> = {
  /** Makes a new unique id. */
  makeId: () => string;
  /** Makes the `stepId` of the copy of a top step. The default adds "-copy" to the old one. */
  makeTopStepId?: (steps: T[]) => string;
};

/**
 * Puts a deep copy after the step with this id. The copy and each child get a new id and a new unique
 * `stepId`, so a condition that refers to a step by `stepId` never refers to two steps (research R6).
 * Returns the new list and the id of the copy, or null when no step has this id.
 */
export const duplicateStep = <T extends TreeStep>(
  steps: T[],
  id: string,
  options: DuplicateOptions<T>
): { steps: T[]; copyId: string } | null => {
  const found = findStep(steps, id);
  if (!found) return null;

  const usedStepIds = new Set<string>();
  const collect = (node: AnyNode) => {
    usedStepIds.add(node.stepId);
    slotsOf(node).forEach((slot) => slot.list.forEach(collect));
  };
  steps.forEach(collect);

  const uniqueStepId = (base: string): string => {
    let candidate = `${base}-copy`;
    let counter = 2;
    while (usedStepIds.has(candidate)) {
      candidate = `${base}-copy-${counter}`;
      counter += 1;
    }
    usedStepIds.add(candidate);
    return candidate;
  };

  const cloneEntry = (entry: StepEntry): StepEntry => {
    const base = { ...entry, id: options.makeId(), stepId: uniqueStepId(entry.stepId) };
    if (base.type === 'Loop') return { ...base, body: base.body.map(cloneEntry) };
    if (base.type === 'If') {
      return { ...base, body: base.body.map(cloneEntry), elseBody: base.elseBody?.map(cloneEntry) };
    }
    return base;
  };

  let copy: AnyNode;
  const original = found.node;
  if (found.isTop) {
    const top = original as T;
    const newId = options.makeId();
    const newStepId = options.makeTopStepId ? options.makeTopStepId(steps) : uniqueStepId(top.stepId);
    usedStepIds.add(newStepId);
    const clone: T = { ...top, id: newId, stepId: newStepId };
    if (top.loopEntry) {
      clone.loopEntry = { ...top.loopEntry, id: newId, stepId: newStepId, body: top.loopEntry.body.map(cloneEntry) };
    }
    if (top.ifEntry) {
      clone.ifEntry = {
        ...top.ifEntry,
        id: newId,
        stepId: newStepId,
        body: top.ifEntry.body.map(cloneEntry),
        elseBody: top.ifEntry.elseBody?.map(cloneEntry),
      };
    }
    copy = clone;
  } else {
    copy = cloneEntry(original as StepEntry);
  }

  const next = editListOf(steps, id, (list, index) => {
    const result = list.slice();
    result.splice(index + 1, 0, copy);
    return result;
  });
  return next ? { steps: next, copyId: copy.id } : null;
};

/** The number of steps inside a block, at all levels. A step with no children gives 0. */
export const countChildren = (node: TreeStep | StepEntry): number =>
  slotsOf(node).reduce((total, slot) => total + slot.list.reduce((sum, child) => sum + 1 + countChildren(child), 0), 0);
